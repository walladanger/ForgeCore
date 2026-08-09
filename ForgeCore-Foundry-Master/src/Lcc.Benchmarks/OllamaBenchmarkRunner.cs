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
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Runs a benchmark definition against an Ollama endpoint, measuring time to
/// first token, tokens per second, and (via the power meter) power/energy.
/// </summary>
public class OllamaBenchmarkRunner : BenchmarkRunnerBase
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;

    public override string RuntimeName => "Ollama";

    public OllamaBenchmarkRunner(HttpClient httpClient, NvidiaPowerMeter powerMeter, string baseUrl = "http://localhost:11434")
        : base(powerMeter)
    {
        _httpClient = httpClient;
        _baseUrl = baseUrl.TrimEnd('/');
    }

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
            prompt = definition.Prompt,
            stream = false,
            options = new
            {
                num_predict = ResolveMaxTokens(definition, options),
                temperature = ResolveTemperature(definition, options)
            },
            keep_alive = ResolveOption(options, "keep_alive", "5m")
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

    public override async Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken)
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
        catch
        {
            // Offline; return empty.
        }
        return models;
    }
}
