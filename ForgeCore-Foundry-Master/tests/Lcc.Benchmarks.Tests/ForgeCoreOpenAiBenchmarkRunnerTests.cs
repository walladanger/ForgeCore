using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Benchmarks;
using Lcc.Contracts;

namespace Lcc.Benchmarks.Tests;

public class ForgeCoreOpenAiBenchmarkRunnerTests : IDisposable
{
    private const string BaseUrl = "http://127.0.0.1:5271/v1";
    private const string EndpointVariable = "FORGECORE_BENCHMARK_ENDPOINT";

    private readonly string? _previousEndpoint;

    public ForgeCoreOpenAiBenchmarkRunnerTests()
    {
        _previousEndpoint = Environment.GetEnvironmentVariable(EndpointVariable);
        Environment.SetEnvironmentVariable(EndpointVariable, null, EnvironmentVariableTarget.Process);
    }

    public void Dispose()
        => Environment.SetEnvironmentVariable(EndpointVariable, _previousEndpoint, EnvironmentVariableTarget.Process);

    private static BenchmarkDefinition Definition() => new()
    {
        Id = "std-medium",
        Name = "Medium generation",
        Prompt = "Write a haiku about GPUs.",
        MaxTokens = 64,
        Temperature = 0.5
    };

    private static ForgeCoreOpenAiBenchmarkRunner CreateRunner(StubHttpMessageHandler handler, string baseUrl = BaseUrl)
        => new(new HttpClient(handler), new NvidiaPowerMeter(_ => Task.FromResult<double?>(100.0)), baseUrl);

    private static StubHttpMessageHandler StreamingHandler(string sse)
        => new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
        });

    [Fact]
    public void RuntimeName_IsForgeCoreServer()
    {
        Assert.Equal("ForgeCore Server (/v1)", CreateRunner(StreamingHandler("data: [DONE]\n")).RuntimeName);
    }

    [Fact]
    public async Task RunAsync_StreamedDeltas_UsesReportedUsageAndRecordsEndpoint()
    {
        var handler = StreamingHandler(
            "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"}}]}\n" +
            "\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\" world\"}}]}\n" +
            "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":11,\"completion_tokens\":7,\"total_tokens\":18}}\n" +
            "data: [DONE]\n");
        var runner = CreateRunner(handler);

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        Assert.Equal(11, result.PromptTokens);
        Assert.Equal(7, result.GeneratedTokens);
        Assert.True(result.TimeToFirstTokenMs <= result.TotalDurationMs);
        Assert.Empty(result.Error);
        Assert.Contains(result.SettingsSnapshot, s => s.Key == "endpoint" && s.Value == BaseUrl);
        Assert.Equal($"{BaseUrl}/chat/completions", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task RunAsync_LegacyTextDeltas_AreCountedAsGeneratedText()
    {
        var runner = CreateRunner(StreamingHandler(
            "data: {\"choices\":[{\"text\":\"abcdefgh\"}]}\n" +
            "data: [DONE]\n"));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        // No usage block: tokens are estimated at ~4 characters per token.
        Assert.Equal(2, result.GeneratedTokens);
        Assert.Equal(Math.Max(1, (int)Math.Ceiling(Definition().Prompt.Length / 4.0)), result.PromptTokens);
    }

    [Fact]
    public async Task RunAsync_UsageLargerThanSumOfTokens_ReportsDiscrepancy()
    {
        var runner = CreateRunner(StreamingHandler(
            "data: {\"choices\":[{\"delta\":{\"content\":\"hi\"}}]}\n" +
            "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":5,\"completion_tokens\":5,\"total_tokens\":99}}\n" +
            "data: [DONE]\n"));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Completed, result.Status);
        Assert.Contains("99 total tokens", result.Error);
    }

    [Fact]
    public async Task RunAsync_OptionsOverrideRequestPayload()
    {
        var handler = StreamingHandler("data: [DONE]\n");
        var runner = CreateRunner(handler);
        var options = new Dictionary<string, string>
        {
            ["num_predict"] = "256",
            ["temperature"] = "0.25"
        };

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", options, CancellationToken.None);

        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains("\"max_tokens\":256", body);
        Assert.Contains("\"temperature\":0.25", body);
        Assert.Contains(result.SettingsSnapshot, s => s.Key == "temperature" && s.Value == "0.25");
    }

    [Fact]
    public async Task RunAsync_ErrorStatus_MarksRunFailedWithTrimmedBody()
    {
        var longBody = new string('x', 400);
        var runner = CreateRunner(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent(longBody)
        }));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Failed, result.Status);
        Assert.Contains("502", result.Error);
        Assert.EndsWith("...", result.Error);
    }

    [Fact]
    public async Task RunAsync_ErrorStatusWithEmptyBody_ReportsEmptyBody()
    {
        var runner = CreateRunner(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(string.Empty)
        }));

        var result = await runner.RunAsync(Definition(), "qwen3:0.6b", null, CancellationToken.None);

        Assert.Equal(BenchmarkRunStatus.Failed, result.Status);
        Assert.Contains("empty response body", result.Error);
    }

    [Fact]
    public void Constructor_EndpointEnvironmentVariable_OverridesBaseUrl()
    {
        Environment.SetEnvironmentVariable(EndpointVariable, "http://example.test:9000/v1/", EnvironmentVariableTarget.Process);
        var handler = StreamingHandler("data: [DONE]\n");
        var runner = CreateRunner(handler);

        runner.GetAvailableModelsAsync(CancellationToken.None).GetAwaiter().GetResult();

        Assert.Equal("http://example.test:9000/v1/models", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task GetAvailableModelsAsync_DeduplicatesAndSortsModelIds()
    {
        var handler = StubHttpMessageHandler.Json(HttpStatusCode.OK, """
        {"data": [{"id": "llama3:8b"}, {"id": "LLAMA3:8B"}, {"id": "qwen3:0.6b"}, {"id": "  "}]}
        """);
        var runner = CreateRunner(handler);

        var models = await runner.GetAvailableModelsAsync(CancellationToken.None);

        Assert.Equal(new[] { "llama3:8b", "qwen3:0.6b" }, models);
    }

    [Fact]
    public async Task GetAvailableModelsAsync_ErrorOrMalformedResponse_ReturnsEmpty()
    {
        Assert.Empty(await CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, "{}"))
            .GetAvailableModelsAsync(CancellationToken.None));
        Assert.Empty(await CreateRunner(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}"))
            .GetAvailableModelsAsync(CancellationToken.None));
        Assert.Empty(await CreateRunner(StubHttpMessageHandler.Throws(new HttpRequestException("offline")))
            .GetAvailableModelsAsync(CancellationToken.None));
    }
}
