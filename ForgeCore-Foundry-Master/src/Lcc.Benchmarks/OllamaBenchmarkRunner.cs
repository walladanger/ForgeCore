using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Runs a benchmark definition against an Ollama endpoint, measuring time to
/// first token, tokens per second, and (via the power meter) power/energy.
/// </summary>
public class OllamaBenchmarkRunner : IBenchmarkRunner
{
    private readonly HttpClient _httpClient;
    private readonly NvidiaPowerMeter _powerMeter;
    private readonly ILogger<OllamaBenchmarkRunner> _logger;
    private readonly string _baseUrl;

    public string RuntimeName => "Ollama";

    public OllamaBenchmarkRunner(
        HttpClient httpClient,
        NvidiaPowerMeter powerMeter,
        string baseUrl = "http://localhost:11434",
        ILogger<OllamaBenchmarkRunner>? logger = null)
    {
        _httpClient = httpClient;
        _powerMeter = powerMeter;
        _logger = logger ?? NullLogger<OllamaBenchmarkRunner>.Instance;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public async Task<BenchmarkRunResult> RunAsync(
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        CancellationToken cancellationToken)
    {
        var result = new BenchmarkRunResult
        {
            DefinitionId = definition.Id,
            DefinitionName = definition.Name,
            RuntimeName = RuntimeName,
            Model = model,
            StartedAt = DateTime.UtcNow,
            Status = BenchmarkRunStatus.Running
        };

        // Snapshot the context used for comparison validity.
        if (options != null)
        {
            foreach (var (key, value) in options)
            {
                result.SettingsSnapshot.Add(new SettingSnapshot { Key = key, Value = value });
            }
        }

        var maxTokens = options != null && options.TryGetValue("num_predict", out var np) && int.TryParse(np, out var npv)
            ? npv
            : definition.MaxTokens ?? 128;
        var temperature = options != null && options.TryGetValue("temperature", out var t) && double.TryParse(t, out var tv)
            ? tv
            : definition.Temperature ?? 0.7;
        var keepAlive = options != null && options.TryGetValue("keep_alive", out var ka)
            ? ka
            : "5m";

        try
        {
            var power = await _powerMeter.MeasureWhileAsync(
                async ct =>
                {
                    await RunSingleGenerationAsync(result, definition, model, maxTokens, temperature, keepAlive, ct);
                },
                TimeSpan.FromMilliseconds(250),
                TimeSpan.FromSeconds(1.5),
                cancellationToken);

            result.AvgPowerWatts = power.AvgPowerWatts;
            result.PeakPowerWatts = power.PeakPowerWatts;
            result.EnergyWattHours = power.EnergyWattHours;
            result.IdleBaselineWatts = power.IdleBaselineWatts;
            result.AttributedEnergyWattHours = power.AttributedEnergyWattHours;
            result.PowerSource = power.Source == PowerSourceKind.DeviceTelemetry ? "DeviceTelemetry" : "Unknown";
            result.Status = BenchmarkRunStatus.Completed;
            result.FinishedAt = DateTime.UtcNow;
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Benchmark {Definition} failed against {BaseUrl}.", definition.Id, _baseUrl);
            result.Status = BenchmarkRunStatus.Failed;
            result.Error = ex.Message;
            result.FinishedAt = DateTime.UtcNow;
            return result;
        }
    }

    private async Task RunSingleGenerationAsync(
        BenchmarkRunResult result,
        BenchmarkDefinition definition,
        string model,
        int maxTokens,
        double temperature,
        string keepAlive,
        CancellationToken cancellationToken)
    {
        var requestBody = new
        {
            model,
            prompt = definition.Prompt,
            stream = false,
            options = new
            {
                num_predict = maxTokens,
                temperature
            },
            keep_alive = keepAlive
        };

        var stopwatch = Stopwatch.StartNew();
        var json = JsonSerializer.Serialize(requestBody);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await _httpClient.PostAsync($"{_baseUrl}/api/generate", content, cancellationToken);
        stopwatch.Stop();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Ollama returned {(int)response.StatusCode} for benchmark.");
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var node = JsonNode.Parse(body);

        // Ollama reports durations in nanoseconds.
        long evalCount = node?["eval_count"]?.GetValue<long?>() ?? 0;
        long evalDurationNs = node?["eval_duration"]?.GetValue<long?>() ?? 0;
        long promptEvalCount = node?["prompt_eval_count"]?.GetValue<long?>() ?? 0;
        long totalDurationNs = node?["total_duration"]?.GetValue<long?>() ?? 0;
        long loadDurationNs = node?["load_duration"]?.GetValue<long?>() ?? 0;

        result.PromptTokens = (int)promptEvalCount;
        result.GeneratedTokens = (int)evalCount;
        result.TotalDurationMs = Math.Round(totalDurationNs / 1_000_000.0, 1);
        result.TokensPerSecond = evalDurationNs > 0 ? Math.Round(evalCount / (evalDurationNs / 1_000_000_000.0), 2) : 0.0;

        // Time to first token: Ollama non-streaming reports prompt eval time; the
        // first token effectively lands after prompt processing (load excluded).
        long promptEvalNs = node?["prompt_eval_duration"]?.GetValue<long?>() ?? 0;
        double ttft = (loadDurationNs + promptEvalNs) / 1_000_000.0;
        result.TimeToFirstTokenMs = Math.Round(ttft, 1);

        result.Error = string.Empty;
    }

    public async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken)
    {
        var models = new List<string>();
        try
        {
            var response = await _httpClient.GetAsync($"{_baseUrl}/api/tags", cancellationToken);
            if (!response.IsSuccessStatusCode) return models;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var node = JsonNode.Parse(body);
            var modelsNode = node?["models"]?.AsArray();
            if (modelsNode == null) return models;

            foreach (var m in modelsNode)
            {
                var name = m?["name"]?.ToString();
                if (!string.IsNullOrEmpty(name)) models.Add(name);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Offline; return empty.
            _logger.LogDebug(exception, "Could not list Ollama models from {BaseUrl}.", _baseUrl);
        }
        return models;
    }
}
