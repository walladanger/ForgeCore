using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ForgeCore.Server.Models;

namespace ForgeCore.Server.Services;

public sealed class InferenceProxy
{
    private static readonly HashSet<string> AllowedRoutes = new(StringComparer.OrdinalIgnoreCase)
    {
        "/models",
        "/chat/completions",
        "/completions",
        "/embeddings"
    };

    private readonly ForgeCoreConfigStore _configStore;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly InferenceTelemetryService _telemetry;
    private readonly ILogger<InferenceProxy> _logger;

    public InferenceProxy(
        ForgeCoreConfigStore configStore,
        IHttpClientFactory httpClientFactory,
        InferenceTelemetryService telemetry,
        ILogger<InferenceProxy> logger)
    {
        _configStore = configStore;
        _httpClientFactory = httpClientFactory;
        _telemetry = telemetry;
        _logger = logger;
    }

    public async Task ProxyAsync(HttpContext context, string route, CancellationToken cancellationToken)
    {
        if (!AllowedRoutes.Contains(route))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var runtime = _configStore.GetActiveRuntime();
        if (runtime is null)
        {
            _logger.LogWarning("Rejected {Route}: no enabled active runtime is configured.", route);
            await WriteUnavailableAsync(context, "No enabled active runtime is configured.", cancellationToken);
            return;
        }

        var target = runtime.BaseUrl.TrimEnd('/') + route + context.Request.QueryString;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);
        var requestBody = Array.Empty<byte>();
        var modelName = "";
        var streaming = false;
        if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, cancellationToken);
            requestBody = body.ToArray();
            TryReadRequestShape(requestBody, out modelName, out streaming);
            request.Content = new ByteArrayContent(requestBody);
            if (!string.IsNullOrWhiteSpace(context.Request.ContentType))
            {
                request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(context.Request.ContentType);
            }
        }

        if (context.Request.Headers.TryGetValue("Authorization", out var authorization))
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization.ToArray());
        }

        try
        {
            var client = _httpClientFactory.CreateClient("inference");
            using var telemetryScope = _telemetry.Begin(route, runtime.DisplayName, modelName, streaming);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            context.Response.StatusCode = (int)response.StatusCode;
            if (response.Content.Headers.ContentType is not null)
            {
                context.Response.ContentType = response.Content.Headers.ContentType.ToString();
            }

            foreach (var header in response.Headers)
            {
                context.Response.Headers[header.Key] = header.Value.ToArray();
            }

            context.Response.Headers.Remove("transfer-encoding");
            var usage = await CopyResponseWithTelemetryAsync(response, context, telemetryScope, cancellationToken);
            telemetryScope.Complete(
                (int)response.StatusCode,
                usage.PromptTokens,
                usage.CompletionTokens,
                usage.TotalTokens,
                EstimateCostUsd(usage.TotalTokens));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Proxying {Route} to runtime {RuntimeId} at {Target} failed.",
                route,
                runtime.Id,
                target);
            await WriteUnavailableAsync(
                context,
                $"Active runtime '{runtime.DisplayName}' is unavailable at {runtime.BaseUrl}.",
                cancellationToken);
        }
    }

    private static async Task<UsageSummary> CopyResponseWithTelemetryAsync(
        HttpResponseMessage response,
        HttpContext context,
        InferenceTelemetryService.InferenceTelemetryScope telemetryScope,
        CancellationToken cancellationToken)
    {
        const int captureLimit = 1_000_000;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var capture = new MemoryStream();
        var buffer = new byte[64 * 1024];
        var first = true;
        var estimatedStreamingTokens = 0;

        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (first)
            {
                telemetryScope.MarkFirstByte();
                first = false;
            }

            if (capture.Length < captureLimit)
            {
                var writable = Math.Min(read, captureLimit - (int)capture.Length);
                capture.Write(buffer, 0, writable);
            }

            await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        if (first)
        {
            telemetryScope.MarkFirstByte();
        }

        var text = Encoding.UTF8.GetString(capture.ToArray());
        var usage = TryReadUsage(text, out estimatedStreamingTokens);
        if (usage.CompletionTokens == 0 && estimatedStreamingTokens > 0)
        {
            usage.CompletionTokens = estimatedStreamingTokens;
            usage.TotalTokens = usage.PromptTokens + usage.CompletionTokens;
        }

        return usage;
    }

    private static void TryReadRequestShape(byte[] body, out string modelName, out bool streaming)
    {
        modelName = "";
        streaming = false;
        if (body.Length == 0)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("model", out var model))
            {
                modelName = model.GetString() ?? "";
            }
            if (document.RootElement.TryGetProperty("stream", out var stream))
            {
                streaming = stream.ValueKind == JsonValueKind.True;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // Non-JSON or unexpectedly shaped requests can still be proxied; they just do not
            // contribute model metadata.
        }
    }

    private static UsageSummary TryReadUsage(string text, out int estimatedStreamingTokens)
    {
        estimatedStreamingTokens = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return new UsageSummary();
        }

        if (TryReadUsageObject(text, out var directUsage))
        {
            return directUsage;
        }

        var latestUsage = new UsageSummary();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var payload = line[5..].Trim();
            if (payload.Length == 0 || payload == "[DONE]")
            {
                continue;
            }

            if (TryReadUsageObject(payload, out var sseUsage) && sseUsage.TotalTokens > 0)
            {
                latestUsage = sseUsage;
            }

            if (payload.Contains("\"content\"", StringComparison.OrdinalIgnoreCase) ||
                payload.Contains("\"text\"", StringComparison.OrdinalIgnoreCase))
            {
                estimatedStreamingTokens++;
            }
        }

        return latestUsage;
    }

    private static bool TryReadUsageObject(string json, out UsageSummary usage)
    {
        usage = new UsageSummary();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("usage", out var usageElement))
            {
                return false;
            }

            usage.PromptTokens = ReadInt(usageElement, "prompt_tokens");
            usage.CompletionTokens = ReadInt(usageElement, "completion_tokens");
            usage.TotalTokens = ReadInt(usageElement, "total_tokens");
            if (usage.TotalTokens == 0)
            {
                usage.TotalTokens = usage.PromptTokens + usage.CompletionTokens;
            }
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static int ReadInt(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return 0;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(value.GetString(), out var number) => number,
            _ => 0
        };
    }

    private static double EstimateCostUsd(int totalTokens)
    {
        const double localAccountingRatePerMillionTokens = 0.00;
        return totalTokens / 1_000_000.0 * localAccountingRatePerMillionTokens;
    }

    private sealed class UsageSummary
    {
        public int PromptTokens { get; set; }
        public int CompletionTokens { get; set; }
        public int TotalTokens { get; set; }
    }

    private static async Task WriteUnavailableAsync(
        HttpContext context,
        string message,
        CancellationToken cancellationToken)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            error = new
            {
                message,
                type = "forgecore_backend_unavailable"
            }
        }, cancellationToken);
    }
}
