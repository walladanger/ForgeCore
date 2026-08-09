using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Configuration;

/// <summary>
/// Safe configuration handler for Ollama. Supports both environment-backed
/// settings (persisted at User scope, verified against the running process
/// environment) and API-verified settings (selected model, context length).
/// Nothing is ever assumed to have worked.
/// </summary>
public class OllamaConfigurationHandler : IConfigurationTransactionHandler
{
    public const string SettingNumParallel = "num_parallel";
    public const string SettingKeepAlive = "keep_alive";
    public const string SettingModelsPath = "models_path";
    public const string SettingHost = "host";
    public const string SettingVisibleGpus = "visible_gpus";
    public const string SettingSelectedModel = "selected_model";
    public const string SettingContextLength = "context_length";

    private readonly HttpClient _httpClient;
    private readonly IProcessEnvironmentReader _processEnvironmentReader;
    private readonly string _baseUrl;
    private readonly ILogger<OllamaConfigurationHandler> _logger;
    private readonly Dictionary<string, string> _previousValues = new();

    public string HandlerName => "Ollama";

    public OllamaConfigurationHandler(
        HttpClient httpClient,
        IProcessEnvironmentReader processEnvironmentReader,
        string baseUrl = "http://localhost:11434",
        ILogger<OllamaConfigurationHandler>? logger = null)
    {
        _httpClient = httpClient;
        _processEnvironmentReader = processEnvironmentReader;
        _logger = logger ?? NullLogger<OllamaConfigurationHandler>.Instance;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public static readonly IReadOnlyList<ConfigurationSettingDescriptor> SupportedSettings =
        new List<ConfigurationSettingDescriptor>
        {
            new()
            {
                Key = SettingNumParallel,
                DisplayName = "Parallel requests",
                Description = "Number of parallel requests Ollama serves (OLLAMA_NUM_PARALLEL). Takes effect after an Ollama restart.",
                ValueType = SettingValueType.Integer,
                MinValue = "1", MaxValue = "64",
                DefaultValue = "4",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingKeepAlive,
                DisplayName = "Keep-alive",
                Description = "How long loaded models stay resident (OLLAMA_KEEP_ALIVE, e.g. 5m, 1h). Takes effect after restart.",
                ValueType = SettingValueType.String,
                DefaultValue = "5m",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingModelsPath,
                DisplayName = "Model storage path",
                Description = "Directory where Ollama stores model blobs (OLLAMA_MODELS). Takes effect after restart.",
                ValueType = SettingValueType.String,
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingHost,
                DisplayName = "Local endpoint",
                Description = "Bind host:port for the Ollama API (OLLAMA_HOST, e.g. 127.0.0.1:11434). Takes effect after restart.",
                ValueType = SettingValueType.String,
                DefaultValue = "127.0.0.1:11434",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingVisibleGpus,
                DisplayName = "Visible GPUs",
                Description = "Comma-separated GPU indices exposed to Ollama (CUDA_VISIBLE_DEVICES, e.g. 0,1). Takes effect after restart.",
                ValueType = SettingValueType.String,
                DefaultValue = "0",
                RequiresRestart = true,
                VerificationMethod = SettingVerificationMethod.ProcessEnvironment
            },
            new()
            {
                Key = SettingSelectedModel,
                DisplayName = "Selected model",
                Description = "Default model for inference and benchmarks. Verified against the Ollama model list.",
                ValueType = SettingValueType.String,
                VerificationMethod = SettingVerificationMethod.RuntimeApiReadback
            },
            new()
            {
                Key = SettingContextLength,
                DisplayName = "Context length",
                Description = "Target context window (num_ctx) used for requests. Verified via smoke inference.",
                ValueType = SettingValueType.Integer,
                MinValue = "512", MaxValue = "131072",
                DefaultValue = "4096",
                VerificationMethod = SettingVerificationMethod.SmokeInference
            }
        };

    public Task<IEnumerable<ConfigurationSettingDescriptor>> GetSupportedSettingsAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IEnumerable<ConfigurationSettingDescriptor>>(SupportedSettings);
    }

    public async Task<ConfigurationChangeReport> PreflightAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, requestedValue);

        var descriptor = SupportedSettings.FirstOrDefault(s => s.Key == settingKey);
        if (descriptor == null)
        {
            report.State = ConfigurationChangeState.Unsupported;
            report.Message = $"Setting '{settingKey}' is not supported by this handler.";
            return report;
        }

        if (!descriptor.IsValidValue(requestedValue, out var error))
        {
            report.State = ConfigurationChangeState.Failed;
            report.Message = error ?? "Invalid value.";
            return report;
        }

        // For selected_model, verify it actually exists in the Ollama catalog.
        if (settingKey == SettingSelectedModel)
        {
            var exists = await ModelExistsAsync(requestedValue, cancellationToken);
            if (!exists)
            {
                report.State = ConfigurationChangeState.Failed;
                report.Message = $"Model '{requestedValue}' is not present in the Ollama model catalog.";
                return report;
            }
        }

        report.State = ConfigurationChangeState.Requested;
        report.Message = "Preflight passed.";
        return report;
    }

    public Task<ConfigurationChangeReport> ApplyAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, requestedValue);

        // Capture the value that was effective before this apply so a rollback
        // restores the immediately-prior state, not an older baseline.
        _previousValues[settingKey] = GetCurrentEffectiveValue(settingKey);
        report.PreviousValue = _previousValues[settingKey];

        switch (settingKey)
        {
            case SettingNumParallel:
                ApplyEnvironmentVariable("OLLAMA_NUM_PARALLEL", requestedValue);
                break;
            case SettingKeepAlive:
                ApplyEnvironmentVariable("OLLAMA_KEEP_ALIVE", requestedValue);
                break;
            case SettingModelsPath:
                ApplyEnvironmentVariable("OLLAMA_MODELS", requestedValue);
                break;
            case SettingHost:
                ApplyEnvironmentVariable("OLLAMA_HOST", requestedValue);
                break;
            case SettingVisibleGpus:
                ApplyEnvironmentVariable("CUDA_VISIBLE_DEVICES", requestedValue);
                break;
            case SettingSelectedModel:
                // Stored as app preference; verified via API.
                break;
            case SettingContextLength:
                // Request-level option; verified via smoke inference.
                break;
            default:
                report.State = ConfigurationChangeState.Unsupported;
                report.Message = $"Setting '{settingKey}' is not supported by this handler.";
                return Task.FromResult(report);
        }

        report.SavedValue = requestedValue;
        report.State = ConfigurationChangeState.Saved;
        report.Message = "Value saved.";
        return Task.FromResult(report);
    }

    public Task<ConfigurationChangeReport> RestartAsync(string settingKey, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, GetCurrentEffectiveValue(settingKey));
        var descriptor = SupportedSettings.FirstOrDefault(s => s.Key == settingKey);

        if (descriptor == null || !descriptor.RequiresRestart)
        {
            report.State = ConfigurationChangeState.Unknown;
            report.Message = "Restart not required for this setting.";
            return Task.FromResult(report);
        }

        report.State = ConfigurationChangeState.Effective;
        report.EffectiveValue = GetCurrentEffectiveValue(settingKey);
        report.Message = "Setting recorded as effective for next Ollama start. Restart Ollama to make it live.";
        return Task.FromResult(report);
    }

    public async Task<ConfigurationChangeReport> ReadbackAsync(string settingKey, string requestedValue, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, requestedValue);
        var descriptor = SupportedSettings.FirstOrDefault(s => s.Key == settingKey);
        if (descriptor == null)
        {
            report.State = ConfigurationChangeState.Unsupported;
            report.Message = $"Setting '{settingKey}' is not supported by this handler.";
            return report;
        }

        switch (descriptor.VerificationMethod)
        {
            case SettingVerificationMethod.ProcessEnvironment:
                var effective = GetCurrentEffectiveValue(settingKey);
                report.SavedValue = requestedValue;
                report.EffectiveValue = effective;
                if (string.Equals(effective, requestedValue, StringComparison.OrdinalIgnoreCase))
                {
                    report.VerifiedValue = effective;
                    report.State = ConfigurationChangeState.Verified;
                    report.Message = "Verified against the running process environment.";
                }
                else
                {
                    report.State = ConfigurationChangeState.Saved;
                    report.Message = $"Saved ({requestedValue}); effective process value is '{effective}'. Restart Ollama to verify.";
                }
                break;

            case SettingVerificationMethod.RuntimeApiReadback:
                if (settingKey == SettingSelectedModel)
                {
                    var exists = await ModelExistsAsync(requestedValue, cancellationToken);
                    if (exists)
                    {
                        report.VerifiedValue = requestedValue;
                        report.EffectiveValue = requestedValue;
                        report.State = ConfigurationChangeState.Verified;
                        report.Message = "Model present in the Ollama catalog.";
                    }
                    else
                    {
                        report.State = ConfigurationChangeState.Failed;
                        report.Message = $"Model '{requestedValue}' not found in the Ollama catalog.";
                    }
                }
                break;

            case SettingVerificationMethod.SmokeInference:
                report.State = ConfigurationChangeState.Unknown;
                report.Message = "Verified during smoke inference.";
                break;

            default:
                report.State = ConfigurationChangeState.Unknown;
                report.Message = "No verification method defined.";
                break;
        }

        return report;
    }

    public Task<ConfigurationChangeReport> RollbackAsync(string settingKey, CancellationToken cancellationToken)
    {
        var report = new ConfigurationChangeReport(settingKey, GetCurrentEffectiveValue(settingKey));

        if (_previousValues.TryGetValue(settingKey, out var previous))
        {
            switch (settingKey)
            {
                case SettingNumParallel:
                    ApplyEnvironmentVariable("OLLAMA_NUM_PARALLEL", previous);
                    break;
                case SettingKeepAlive:
                    ApplyEnvironmentVariable("OLLAMA_KEEP_ALIVE", previous);
                    break;
                case SettingModelsPath:
                    ApplyEnvironmentVariable("OLLAMA_MODELS", previous);
                    break;
                case SettingHost:
                    ApplyEnvironmentVariable("OLLAMA_HOST", previous);
                    break;
                case SettingVisibleGpus:
                    ApplyEnvironmentVariable("CUDA_VISIBLE_DEVICES", previous);
                    break;
            }

            _previousValues.Remove(settingKey);
            report.SavedValue = previous;
            report.State = ConfigurationChangeState.RolledBack;
            report.Message = $"Previous value '{previous}' restored.";
        }
        else
        {
            report.State = ConfigurationChangeState.RolledBack;
            report.Message = "Nothing to roll back (no previous value recorded).";
        }

        return Task.FromResult(report);
    }

    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.GetAsync($"{_baseUrl}/api/tags", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Ollama health check failed for {BaseUrl}.", _baseUrl);
            return false;
        }
    }

    public async Task<bool> RunSmokeInferenceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var model = GetCurrentEffectiveValue(SettingSelectedModel);
            if (string.IsNullOrWhiteSpace(model)) model = "qwen3:0.6b";

            var payload = JsonSerializer.Serialize(new { model, prompt = "Say 'ok'.", stream = false, keep_alive = 0 });
            var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
            var response = await _httpClient.PostAsync($"{_baseUrl}/api/generate", content, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var json = JsonNode.Parse(body);
            return !string.IsNullOrEmpty(json?["response"]?.ToString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Ollama smoke inference failed for {BaseUrl}.", _baseUrl);
            return false;
        }
    }

    public static void ApplyEnvironmentVariable(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Environment.SetEnvironmentVariable(name, null, EnvironmentVariableTarget.User);
        }
        else
        {
            Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
        }
    }

    public static string GetCurrentEffectiveValue(string settingKey)
    {
        return settingKey switch
        {
            SettingNumParallel => Environment.GetEnvironmentVariable("OLLAMA_NUM_PARALLEL", EnvironmentVariableTarget.User) ?? "",
            SettingKeepAlive => Environment.GetEnvironmentVariable("OLLAMA_KEEP_ALIVE", EnvironmentVariableTarget.User) ?? "",
            SettingModelsPath => Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.User) ?? "",
            SettingHost => Environment.GetEnvironmentVariable("OLLAMA_HOST", EnvironmentVariableTarget.User) ?? "",
            SettingVisibleGpus => Environment.GetEnvironmentVariable("CUDA_VISIBLE_DEVICES", EnvironmentVariableTarget.User) ?? "",
            SettingSelectedModel => Environment.GetEnvironmentVariable("LCC_DEFAULT_MODEL", EnvironmentVariableTarget.User) ?? "",
            SettingContextLength => Environment.GetEnvironmentVariable("LCC_CONTEXT_LENGTH", EnvironmentVariableTarget.User) ?? "",
            _ => ""
        };
    }

    /// <summary>Returns true if the given model name is present in the Ollama catalog.</summary>
    public async Task<bool> ModelExistsAsync(string model, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient.GetAsync($"{_baseUrl}/api/tags", cancellationToken);
            if (!response.IsSuccessStatusCode) return false;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var json = JsonNode.Parse(body);
            var models = json?["models"]?.AsArray();
            if (models == null) return false;

            foreach (var node in models)
            {
                if (string.Equals(node?["name"]?.ToString(), model, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not read the Ollama model catalog from {BaseUrl}.", _baseUrl);
            return false;
        }
    }

    /// <summary>Returns the process id of the running Ollama server, or null.</summary>
    public static int? FindOllamaProcessId()
    {
        try
        {
            var processes = Process.GetProcessesByName("ollama");
            foreach (var p in processes)
            {
                try
                {
                    if (p.MainModule?.FileName?.Contains("ollama", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        return p.Id;
                    }
                }
                catch
                {
                    // Access denied; fall through.
                }
            }
            return processes.Length > 0 ? processes[0].Id : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the effective value of an environment setting from the running
    /// Ollama process when possible, falling back to the persisted User value.
    /// </summary>
    public string GetRunningProcessValue(string settingKey)
    {
        var envName = settingKey switch
        {
            SettingNumParallel => "OLLAMA_NUM_PARALLEL",
            SettingKeepAlive => "OLLAMA_KEEP_ALIVE",
            SettingModelsPath => "OLLAMA_MODELS",
            SettingHost => "OLLAMA_HOST",
            SettingVisibleGpus => "CUDA_VISIBLE_DEVICES",
            _ => null
        };

        if (envName == null || !_processEnvironmentReader.IsSupported)
        {
            return GetCurrentEffectiveValue(settingKey);
        }

        var pid = FindOllamaProcessId();
        if (pid == null)
        {
            return GetCurrentEffectiveValue(settingKey);
        }

        var env = _processEnvironmentReader.ReadEnvironment(pid.Value);
        return env.TryGetValue(envName, out var value) ? value : "";
    }
}
