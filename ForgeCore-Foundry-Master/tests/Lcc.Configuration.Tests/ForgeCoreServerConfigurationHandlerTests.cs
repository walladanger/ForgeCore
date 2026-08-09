using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Configuration;
using Lcc.Contracts;

namespace Lcc.Configuration.Tests;

public class ForgeCoreServerConfigurationHandlerTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public List<string> RequestUris { get; } = new();

        public static StubHandler Status(HttpStatusCode statusCode)
            => new(_ => new HttpResponseMessage(statusCode) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return Task.FromResult(_responder(request));
        }
    }

    private static ForgeCoreServerConfigurationHandler CreateHandler(StubHandler handler)
        => new(new HttpClient(handler));

    [Fact]
    public void HandlerName_IsForgeCoreServer()
    {
        Assert.Equal("ForgeCore Server", CreateHandler(StubHandler.Status(HttpStatusCode.OK)).HandlerName);
    }

    [Fact]
    public async Task GetSupportedSettingsAsync_ExposesEveryDocumentedSetting()
    {
        var settings = (await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .GetSupportedSettingsAsync(CancellationToken.None)).ToList();

        Assert.Equal(ForgeCoreServerConfigurationHandler.SupportedSettings.Count, settings.Count);
        Assert.Contains(settings, s => s.Key == ForgeCoreServerConfigurationHandler.SettingRuntimeType);
        Assert.Contains(settings, s => s.Key == ForgeCoreServerConfigurationHandler.SettingRuntimeEndpoint);
        Assert.Contains(settings, s => s.Key == ForgeCoreServerConfigurationHandler.SettingApiBaseUrl);
    }

    [Fact]
    public async Task PreflightAsync_UnknownSetting_IsUnsupported()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .PreflightAsync("not_a_setting", "value", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Unsupported, report.State);
        Assert.Contains("not supported", report.Message);
    }

    [Fact]
    public async Task PreflightAsync_ValueOutsideAllowedList_Fails()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .PreflightAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeType, "not-a-runtime", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Failed, report.State);
        Assert.NotEmpty(report.Message);
    }

    [Fact]
    public async Task PreflightAsync_NonAbsoluteEndpoint_Fails()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .PreflightAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeEndpoint, "127.0.0.1 /v1", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Failed, report.State);
        Assert.Contains("absolute URL", report.Message);
    }

    [Fact]
    public async Task PreflightAsync_ValidEndpoint_IsRequested()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .PreflightAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeEndpoint, "http://127.0.0.1:8080/v1", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Requested, report.State);
        Assert.Equal("Preflight passed.", report.Message);
    }

    [Fact]
    public async Task ApplyAsync_ReportsSavedValueAndPreviousValue()
    {
        var handler = CreateHandler(StubHandler.Status(HttpStatusCode.OK));
        var previous = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(
            ForgeCoreServerConfigurationHandler.SettingDataTableMode);

        var report = await handler.ApplyAsync(
            ForgeCoreServerConfigurationHandler.SettingDataTableMode, "compact", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Saved, report.State);
        Assert.Equal("compact", report.SavedValue);
        Assert.Equal(previous, report.PreviousValue);
    }

    [Fact]
    public async Task RestartAsync_ReportsEffectiveValue()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .RestartAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeType, CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Effective, report.State);
        Assert.Equal(
            ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(ForgeCoreServerConfigurationHandler.SettingRuntimeType),
            report.EffectiveValue);
    }

    [Fact]
    public async Task ReadbackAsync_MatchingValue_IsVerified()
    {
        var effective = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(
            ForgeCoreServerConfigurationHandler.SettingRuntimeType);

        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .ReadbackAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeType, effective, CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Verified, report.State);
        Assert.Equal(effective, report.VerifiedValue);
    }

    [Fact]
    public async Task ReadbackAsync_DivergentValue_StaysSaved()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .ReadbackAsync(ForgeCoreServerConfigurationHandler.SettingRuntimeType, "vllm", CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.Saved, report.State);
        Assert.Null(report.VerifiedValue);
        Assert.Contains("effective value is", report.Message);
    }

    [Fact]
    public async Task RollbackAsync_WithoutPriorApply_ReportsNothingToRollBack()
    {
        var report = await CreateHandler(StubHandler.Status(HttpStatusCode.OK))
            .RollbackAsync(ForgeCoreServerConfigurationHandler.SettingDataTableMode, CancellationToken.None);

        Assert.Equal(ConfigurationChangeState.RolledBack, report.State);
        Assert.Equal("Nothing to roll back.", report.Message);
    }

    [Fact]
    public async Task CheckHealthAsync_QueriesModelsEndpoint()
    {
        var stub = StubHandler.Status(HttpStatusCode.OK);

        Assert.True(await CreateHandler(stub).CheckHealthAsync(CancellationToken.None));
        Assert.EndsWith("/models", Assert.Single(stub.RequestUris));
    }

    [Fact]
    public async Task CheckHealthAsync_ErrorStatusOrTransportFailure_ReturnsFalse()
    {
        Assert.False(await CreateHandler(StubHandler.Status(HttpStatusCode.BadGateway))
            .CheckHealthAsync(CancellationToken.None));
        Assert.False(await CreateHandler(new StubHandler(_ => throw new HttpRequestException("offline")))
            .CheckHealthAsync(CancellationToken.None));
    }

    [Fact]
    public async Task RunSmokeInferenceAsync_PostsToChatCompletions()
    {
        var stub = StubHandler.Status(HttpStatusCode.OK);

        Assert.True(await CreateHandler(stub).RunSmokeInferenceAsync(CancellationToken.None));
        Assert.EndsWith("/chat/completions", Assert.Single(stub.RequestUris));
    }

    [Fact]
    public async Task RunSmokeInferenceAsync_ErrorStatusOrTransportFailure_ReturnsFalse()
    {
        Assert.False(await CreateHandler(StubHandler.Status(HttpStatusCode.InternalServerError))
            .RunSmokeInferenceAsync(CancellationToken.None));
        Assert.False(await CreateHandler(new StubHandler(_ => throw new HttpRequestException("offline")))
            .RunSmokeInferenceAsync(CancellationToken.None));
    }

    [Fact]
    public void GetRuntimeInventory_ContainsSingleDefaultRuntime()
    {
        var inventory = CreateHandler(StubHandler.Status(HttpStatusCode.OK)).GetRuntimeInventory();

        Assert.Equal(4, inventory.Count);
        var defaultRuntime = Assert.Single(inventory.Where(r => r.IsDefault));
        Assert.Equal("forgecore", defaultRuntime.Id);
        Assert.Contains(inventory, r => r.Id == "ollama" && r.RequiresRestart);
    }

    [Fact]
    public void GetSelectedRuntime_MatchesCurrentRuntimeType()
    {
        var handler = CreateHandler(StubHandler.Status(HttpStatusCode.OK));
        var runtimeType = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(
            ForgeCoreServerConfigurationHandler.SettingRuntimeType);

        var selected = handler.GetSelectedRuntime();

        var expected = handler.GetRuntimeInventory()
            .FirstOrDefault(r => string.Equals(r.Id, runtimeType, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expected?.Id, selected?.Id);
    }

    [Fact]
    public void GetCurrentEffectiveValue_UnknownSetting_ReturnsEmptyString()
    {
        Assert.Equal(string.Empty, ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue("not_a_setting"));
    }

    [Fact]
    public void ApplyEnvironmentVariable_BlankName_IsIgnored()
    {
        var exception = Record.Exception(() => ForgeCoreServerConfigurationHandler.ApplyEnvironmentVariable("  ", "value"));

        Assert.Null(exception);
    }
}
