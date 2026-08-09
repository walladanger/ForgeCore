using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Configuration;

/// <summary>
/// ForgeCore-owned configuration surface for selecting and validating inference backends.
/// The app treats runtimes as server endpoints behind a single control plane.
/// </summary>
public class ForgeCoreServerConfigurationHandler : IConfigurationTransactionHandler
{
    public const string SettingRuntimeType = "runtime_type";
    public const string SettingRuntimeEndpoint = "runtime_endpoint";
    public const string SettingSelectedModel = "selected_model";
    public const string SettingDataTableMode = "settings_table_mode";
    public const string SettingApiBaseUrl = "control_plane_url";

    private readonly HttpClient _httpClient;
    private readonly Dictionary<string, string> _previousValues = new();
    private readonly List<RuntimeEndpointDescriptor> _runtimeInventory;

    public string HandlerName => "ForgeCore Server";

    public ForgeCoreServerConfigurationHandler(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _runtimeInventory = new List<RuntimeEndpointDescriptor>
        {
            new() { Id = "forgecore", DisplayName = "ForgeCore Server", RuntimeType = "openai-compatible", BaseUrl = "http://127.0.0.1:5271/v1", IsDefault = true },
            new() { Id = "llama-cpp", DisplayName = "llama.cpp server", RuntimeType = "openai-compatible", BaseUrl = "http://127.0.0.1:8080/v1" },
            new() { Id = "lemonade", DisplayName = "Lemonade Server", RuntimeType = "openai-compatible", BaseUrl = "http://127.0.0.1:8001/v1" },
            new() { Id = "ollama", DisplayName = "Ollama", RuntimeType = "ollama", BaseUrl = "http://127.0.0.1:11434", RequiresRestart = true }
        };
    }

    public static readonly IReadOnlyList<ConfigurationSettingDescriptor> SupportedSettings =
        new List<ConfigurationSettingDescriptor>
        {
            new()
            {
                Key = SettingRuntimeType,
                DisplayName = "Active runtime",
                Description = "Selects which backend ForgeCore routes requests to.",
                ValueType = SettingValueType.String,
                DefaultValue = "forgecore",
                AllowedValues = new[] { "forgecore", "llama.cpp", "lemonade", "ollama", "vllm", "localai" },
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingRuntimeEndpoint,
                DisplayName = "Runtime endpoint",
                Description = "Base URL for the active backend. This is the endpoint ForgeCore will call.",
                ValueType = SettingValueType.String,
                DefaultValue = "http://127.0.0.1:5271/v1",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingSelectedModel,
                DisplayName = "Selected model",
                Description = "The model ForgeCore should route to for local inference and benchmarks.",
                ValueType = SettingValueType.String,
                VerificationMethod = SettingVerificationMethod.RuntimeApiReadback
            },
            new()
            {
                Key = SettingDataTableMode,
                DisplayName = "Settings table mode",
                Description = "Controls whether the settings screen uses a compact table or detailed table layout.",
                ValueType = SettingValueType.String,
                DefaultValue = "detailed",
                AllowedValues = new[] { "compact", "detailed" },
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingApiBaseUrl,
                DisplayName = "Control plane URL",
                Description = "The base URL exposed by your ForgeCore server itself.",
                ValueType = SettingValueType.String,
                DefaultValue = "http://127.0.0.1:5271",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            }
        };

    public Task<IEnumerable<ConfigurationSettingDescriptor>> GetSupportedSettingsAsync(CancellationToken cancellationToken)
        => Task.FromResult<IEnumerable<ConfigurationSettingDescriptor>>(SupportedSettings);

    public Task<ConfigurationChangeReport> PreflightAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, requestedValue);
        if (!ConfigurationHandlerSupport.TryValidate(
                SupportedSettings, settingKey, requestedValue, report, $"Setting '{settingKey}' is not supported.", out _))
        {
            return Task.FromResult(report);
        }

        if (settingKey == SettingRuntimeEndpoint && !Uri.TryCreate(requestedValue, UriKind.Absolute, out _))
        {
            report.State = ConfigurationChangeState.Failed;
            report.Message = "Runtime endpoint must be an absolute URL.";
            return Task.FromResult(report);
        }

        report.State = ConfigurationChangeState.Requested;
        report.Message = "Preflight passed.";
        return Task.FromResult(report);
    }

    public Task<ConfigurationChangeReport> ApplyAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        _previousValues[settingKey] = GetCurrentEffectiveValue(settingKey);
        ApplyEnvironmentVariable(GetEnvironmentVariableName(settingKey), requestedValue);

        return Task.FromResult(new ConfigurationChangeReport(settingKey, requestedValue)
        {
            SavedValue = requestedValue,
            PreviousValue = _previousValues[settingKey],
            State = ConfigurationChangeState.Saved,
            Message = "Value saved."
        });
    }

    public Task<ConfigurationChangeReport> RestartAsync(string settingKey, CancellationToken cancellationToken)
    {
        return Task.FromResult(new ConfigurationChangeReport(settingKey, GetCurrentEffectiveValue(settingKey))
        {
            EffectiveValue = GetCurrentEffectiveValue(settingKey),
            State = ConfigurationChangeState.Effective,
            Message = "ForgeCore control plane will re-read this value on next start."
        });
    }

    public Task<ConfigurationChangeReport> ReadbackAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, requestedValue);
        ConfigurationHandlerSupport.ReportEnvironmentReadback(
            report,
            requestedValue,
            GetCurrentEffectiveValue(settingKey),
            "Verified from ForgeCore settings.",
            (requested, effective) => $"Saved ({requested}); effective value is '{effective}'.");

        return Task.FromResult(report);
    }

    public Task<ConfigurationChangeReport> RollbackAsync(string settingKey, CancellationToken cancellationToken)
    {
        var previous = _previousValues.TryGetValue(settingKey, out var value) ? value : string.Empty;
        ApplyEnvironmentVariable(GetEnvironmentVariableName(settingKey), previous);

        return Task.FromResult(new ConfigurationChangeReport(settingKey, GetCurrentEffectiveValue(settingKey))
        {
            SavedValue = previous,
            State = ConfigurationChangeState.RolledBack,
            Message = string.IsNullOrWhiteSpace(previous) ? "Nothing to roll back." : $"Previous value '{previous}' restored."
        });
    }

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.GetAsync(ResolveRuntimeEndpoint() + "/models", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> RunSmokeInferenceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var model = GetCurrentEffectiveValue(SettingSelectedModel);
            if (string.IsNullOrWhiteSpace(model))
            {
                model = "forgecore-default";
            }

            var payload = JsonSerializer.Serialize(new { model, prompt = "Say 'ok'.", stream = false });
            using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync(ResolveRuntimeEndpoint() + "/chat/completions", content, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveRuntimeEndpoint()
    {
        var endpoint = GetCurrentEffectiveValue(SettingRuntimeEndpoint);
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            endpoint = SupportedSettings.First(s => s.Key == SettingRuntimeEndpoint).DefaultValue ?? "";
        }

        return endpoint.TrimEnd('/');
    }

    public IReadOnlyList<RuntimeEndpointDescriptor> GetRuntimeInventory() => _runtimeInventory;

    public RuntimeEndpointDescriptor? GetSelectedRuntime()
    {
        var runtimeType = GetCurrentEffectiveValue(SettingRuntimeType);
        return _runtimeInventory.FirstOrDefault(r => string.Equals(r.Id, runtimeType, StringComparison.OrdinalIgnoreCase));
    }

    public static void ApplyEnvironmentVariable(string name, string value)
        => ConfigurationHandlerSupport.ApplyEnvironmentVariable(name, value);

    public static string GetCurrentEffectiveValue(string settingKey)
    {
        var envName = GetEnvironmentVariableName(settingKey);
        if (string.IsNullOrEmpty(envName))
        {
            return "";
        }

        return Environment.GetEnvironmentVariable(envName, EnvironmentVariableTarget.User)
            ?? ConfigurationHandlerSupport.FindDescriptor(SupportedSettings, settingKey)?.DefaultValue
            ?? "";
    }

    private static string GetEnvironmentVariableName(string settingKey)
    {
        return settingKey switch
        {
            SettingRuntimeType => "FORGECORE_RUNTIME_TYPE",
            SettingRuntimeEndpoint => "FORGECORE_RUNTIME_ENDPOINT",
            SettingSelectedModel => "FORGECORE_DEFAULT_MODEL",
            SettingDataTableMode => "FORGECORE_SETTINGS_TABLE_MODE",
            SettingApiBaseUrl => "FORGECORE_CONTROL_PLANE_URL",
            _ => string.Empty
        };
    }
}
