using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Benchmarks;
using Lcc.Contracts;

namespace Lcc.Benchmarks.Tests;

public class OllamaBenchmarkRunnerTests
{
    private const string BaseUrl = "http://localhost:11434/";

    private static BenchmarkDefinition Definition() => new()
    {
        Id = "std-medium",
        Name = "Medium generation",
        Prompt = "Write a haiku about GPUs.",
        MaxTokens = 64,
        Temperature = 0.5
    };

    private static NvidiaPowerMeter SyntheticMeter(double watts = 100.0)
        => new(_ => Task.FromResult<double?>(watts));

    private static OllamaBenchmarkRunner CreateRunner(StubHttpMessageHandler handler)
        => new(new HttpClient(handler), SyntheticMeter(), BaseUrl);

    [Fact]
    public void RuntimeName_IsOllama()
    {
        Assert.Equal("Ollama", CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}")).RuntimeName);
    }

    [Fact]
    public async Task RunAsync_SuccessfulGeneration_MapsOllamaDurationsToMetrics()
    {
        // Ollama reports durations in nanoseconds.
        var handler = StubHttpMessageHandler.Json(HttpStatusCode.OK, """
        {
            "eval_count": 40,
            "eval_duration": 2000000000,
            "prompt_eval_count": 12,
            "prompt_eval_duration": 500000000,
            "load_duration": 250000000,
            "total_duration": 3000000000
        }
        """);
        var runner = CreateRunner(handler);

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        Assert.Equal("Ollama", result.RuntimeName);
        Assert.Equal("qwen3:0.6b", result.Model);
        Assert.Equal(12, result.PromptTokens);
        Assert.Equal(40, result.GeneratedTokens);
        Assert.Equal(20.0, result.TokensPerSecond, precision: 2);
        Assert.Equal(3000.0, result.TotalDurationMs, precision: 1);
        Assert.Equal(750.0, result.TimeToFirstTokenMs, precision: 1);
        Assert.Empty(result.Error);
        Assert.NotNull(result.FinishedAt);
        Assert.Equal("DeviceTelemetry", result.PowerSource);
        Assert.Equal("http://localhost:11434/api/generate", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task RunAsync_ZeroEvalDuration_ReportsZeroTokensPerSecond()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.OK, """
        {"eval_count": 40, "eval_duration": 0, "total_duration": 1000000000}
        """));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        Assert.Equal(0.0, result.TokensPerSecond);
    }

    [Fact]
    public async Task RunAsync_OptionsOverrideDefinitionAndAreSnapshotted()
    {
        var handler = StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}");
        var runner = CreateRunner(handler);
        var options = new Dictionary<string, string>
        {
            ["num_predict"] = "256",
            ["temperature"] = "0.1",
            ["keep_alive"] = "30m"
        };

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", options, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        Assert.Equal(3, result.SettingsSnapshot.Count);
        Assert.Contains(result.SettingsSnapshot, s => s.Key == "num_predict" && s.Value == "256");

        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains("\"num_predict\":256", body);
        Assert.Contains("\"keep_alive\":\"30m\"", body);
    }

    [Fact]
    public async Task RunAsync_UnparsableOptions_FallBackToDefinitionValues()
    {
        var handler = StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}");
        var runner = CreateRunner(handler);
        var options = new Dictionary<string, string>
        {
            ["num_predict"] = "not-a-number",
            ["temperature"] = "not-a-number"
        };

        await runner.RunAsync(Definition(), "qwen3:0.6b", options, CancellationToken.None);

        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains("\"num_predict\":64", body);
        Assert.Contains("\"keep_alive\":\"5m\"", body);
    }

    [Fact]
    public async Task RunAsync_ErrorStatus_MarksRunFailedWithStatusCode()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, "{}"));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Failed, result.Status);
        Assert.Contains("503", result.Error);
        Assert.NotNull(result.FinishedAt);
    }

    [Fact]
    public async Task RunAsync_TransportFailure_MarksRunFailed()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Throws(new HttpRequestException("connection refused")));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Failed, result.Status);
        Assert.Contains("connection refused", result.Error);
    }

    [Fact]
    public async Task GetAvailableModelsAsync_ReturnsModelNames()
    {
        var handler = StubHttpMessageHandler.Json(HttpStatusCode.OK, """
        {"models": [{"name": "qwen3:0.6b"}, {"name": "llama3:8b"}, {"name": ""}]}
        """);
        var runner = CreateRunner(handler);

        var models = await runner.GetAvailableModelsAsync(CancellationToken.None);

        Assert.Equal(new[] { "qwen3:0.6b", "llama3:8b" }, models);
        Assert.Equal("http://localhost:11434/api/tags", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task GetAvailableModelsAsync_ErrorStatus_ReturnsEmpty()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, "{}"));

        Assert.Empty(await runner.GetAvailableModelsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetAvailableModelsAsync_MissingModelsArray_ReturnsEmpty()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}"));

        Assert.Empty(await runner.GetAvailableModelsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetAvailableModelsAsync_Offline_ReturnsEmpty()
    {
        var runner = CreateRunner(StubHttpMessageHandler.Throws(new HttpRequestException("offline")));

        Assert.Empty(await runner.GetAvailableModelsAsync(CancellationToken.None));
    }
}
