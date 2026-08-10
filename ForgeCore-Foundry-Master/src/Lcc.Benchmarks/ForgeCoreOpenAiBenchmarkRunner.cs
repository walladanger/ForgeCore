using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Runs app-stored benchmarks through ForgeCore Server's OpenAI-compatible /v1 endpoint.
/// </summary>
public class ForgeCoreOpenAiBenchmarkRunner : BenchmarkRunnerBase
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;

    public override string RuntimeName => "ForgeCore Server (/v1)";

    public ForgeCoreOpenAiBenchmarkRunner(
        HttpClient httpClient,
        NvidiaPowerMeter powerMeter,
        string baseUrl = "http://127.0.0.1:5271/v1")
        : base(powerMeter)
    {
        _httpClient = httpClient;
        _baseUrl = (Environment.GetEnvironmentVariable("FORGECORE_BENCHMARK_ENDPOINT") ?? baseUrl).TrimEnd('/');
    }

    protected override IEnumerable<SettingSnapshot> GetBaseSettingsSnapshot()
        => new[] { new SettingSnapshot { Key = "endpoint", Value = _baseUrl } };

    protected override async Task GenerateAsync(
        BenchmarkRunResult result,
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        CancellationToken cancellationToken)
    {
        var requestBody = new
        {
            model,
            messages = new[]
            {
                new { role = "user", content = definition.Prompt }
            },
            max_tokens = ResolveMaxTokens(definition, options),
            temperature = ResolveTemperature(definition, options),
            stream = true,
            stream_options = new { include_usage = true }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json")
        };

        var stopwatch = Stopwatch.StartNew();
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"ForgeCore endpoint returned {(int)response.StatusCode}: {TrimError(error)}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        var generatedText = new StringBuilder();
        double? ttftMs = null;
        int promptTokens = 0;
        int completionTokens = 0;
        int totalTokens = 0;

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = line["data:".Length..].Trim();
            if (data == "[DONE]")
            {
                break;
            }

            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                promptTokens = ReadInt(usage, "prompt_tokens", promptTokens);
                completionTokens = ReadInt(usage, "completion_tokens", completionTokens);
                totalTokens = ReadInt(usage, "total_tokens", totalTokens);
            }

            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var choice in choices.EnumerateArray())
            {
                if (choice.TryGetProperty("delta", out var delta) &&
                    delta.TryGetProperty("content", out var contentElement))
                {
                    var content = contentElement.GetString() ?? "";
                    if (content.Length > 0)
                    {
                        ttftMs ??= stopwatch.Elapsed.TotalMilliseconds;
                        generatedText.Append(content);
                    }
                }
                else if (choice.TryGetProperty("text", out var textElement))
                {
                    var content = textElement.GetString() ?? "";
                    if (content.Length > 0)
                    {
                        ttftMs ??= stopwatch.Elapsed.TotalMilliseconds;
                        generatedText.Append(content);
                    }
                }
            }
        }

        stopwatch.Stop();
        if (completionTokens <= 0)
        {
            completionTokens = EstimateTokens(generatedText.ToString());
        }
        if (promptTokens <= 0)
        {
            promptTokens = EstimateTokens(definition.Prompt);
        }
        if (totalTokens <= 0)
        {
            totalTokens = promptTokens + completionTokens;
        }

        result.PromptTokens = promptTokens;
        result.GeneratedTokens = completionTokens;
        result.TotalDurationMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1);
        result.TimeToFirstTokenMs = Math.Round(ttftMs ?? stopwatch.Elapsed.TotalMilliseconds, 1);
        result.TokensPerSecond = stopwatch.Elapsed.TotalSeconds > 0
            ? Math.Round(completionTokens / stopwatch.Elapsed.TotalSeconds, 2)
            : 0;
        result.Error = totalTokens > promptTokens + completionTokens
            ? $"Usage block reported {totalTokens} total tokens."
            : string.Empty;
    }

    public override async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken)
    {
        var models = new List<string>();
        try
        {
            var response = await _httpClient.GetAsync($"{_baseUrl}/models", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return models;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var node = JsonNode.Parse(body);
            var data = node?["data"]?.AsArray();
            if (data == null)
            {
                return models;
            }

            foreach (var item in data)
            {
                var id = item?["id"]?.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                {
                    models.Add(id);
                }
            }
        }
        catch
        {
            // Offline; return empty.
        }

        return models.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(model => model).ToList();
    }

    private static int ReadInt(JsonElement element, string property, int fallback)
    {
        return element.TryGetProperty(property, out var value) && value.TryGetInt32(out var parsed)
            ? parsed
            : fallback;
    }

    private static int EstimateTokens(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return Math.Max(1, (int)Math.Ceiling(text.Length / 4.0));
    }

    private static string TrimError(string error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "empty response body";
        }

        return error.Length > 240 ? error[..240] + "..." : error;
    }
}
