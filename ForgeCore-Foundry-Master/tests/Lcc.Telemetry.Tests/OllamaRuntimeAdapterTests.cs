using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Runtime.Ollama;

namespace Lcc.Telemetry.Tests;

public class OllamaRuntimeAdapterTests
{
    private const string BaseUrl = "http://localhost:11434/";

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public List<string> RequestUris { get; } = new();

        public static StubHandler Json(HttpStatusCode statusCode, string body)
            => new(_ => new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return Task.FromResult(_responder(request));
        }
    }

    private static OllamaRuntimeAdapter CreateAdapter(StubHandler handler)
        => new(new HttpClient(handler), BaseUrl);

    [Fact]
    public void RuntimeName_IsOllama()
    {
        Assert.Equal("Ollama", CreateAdapter(StubHandler.Json(HttpStatusCode.OK, "{}")).RuntimeName);
    }

    [Fact]
    public async Task CheckOnlineAsync_SuccessResponse_ReturnsTrue()
    {
        var handler = StubHandler.Json(HttpStatusCode.OK, "{}");

        Assert.True(await CreateAdapter(handler).CheckOnlineAsync(CancellationToken.None));
        Assert.Equal("http://localhost:11434/api/tags", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task CheckOnlineAsync_ErrorStatus_ReturnsFalse()
    {
        Assert.False(await CreateAdapter(StubHandler.Json(HttpStatusCode.InternalServerError, "{}"))
            .CheckOnlineAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CheckOnlineAsync_TransportFailure_ReturnsFalse()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("offline"));

        Assert.False(await CreateAdapter(handler).CheckOnlineAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetLoadedModelsAsync_ReturnsLoadedModelNames()
    {
        var handler = StubHandler.Json(HttpStatusCode.OK, """
        {"models": [{"name": "qwen3:0.6b"}, {"name": "llama3:8b"}, {"name": ""}]}
        """);

        var models = (await CreateAdapter(handler).GetLoadedModelsAsync(CancellationToken.None)).ToList();

        Assert.Equal(new[] { "qwen3:0.6b", "llama3:8b" }, models);
        Assert.Equal("http://localhost:11434/api/ps", Assert.Single(handler.RequestUris));
    }

    [Fact]
    public async Task GetLoadedModelsAsync_NoModelsArray_ReturnsEmpty()
    {
        Assert.Empty(await CreateAdapter(StubHandler.Json(HttpStatusCode.OK, "{}"))
            .GetLoadedModelsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetLoadedModelsAsync_MalformedBody_ReturnsEmpty()
    {
        Assert.Empty(await CreateAdapter(StubHandler.Json(HttpStatusCode.OK, "not json"))
            .GetLoadedModelsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetLoadedModelsAsync_Offline_ReturnsEmpty()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("offline"));

        Assert.Empty(await CreateAdapter(handler).GetLoadedModelsAsync(CancellationToken.None));
    }
}
