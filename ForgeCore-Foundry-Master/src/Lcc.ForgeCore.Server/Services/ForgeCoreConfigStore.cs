using System.Text.Json;
using ForgeCore.Server.Models;

namespace ForgeCore.Server.Services;

public sealed class ForgeCoreConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _configPath;
    private ForgeCoreOptions _options;

    public ForgeCoreConfigStore(IWebHostEnvironment environment)
    {
        _configPath = Environment.GetEnvironmentVariable("FORGECORE_CONFIG")
            ?? Path.Combine(environment.ContentRootPath, "forgecore.json");
        _options = Load(_configPath);
    }

    public string ListenUrl => _options.ListenUrl;

    public ForgeCoreOptions Snapshot()
    {
        lock (_options)
        {
            return Clone(_options);
        }
    }

    public RuntimeDefinition? GetActiveRuntime()
    {
        var snapshot = Snapshot();
        return snapshot.Runtimes.FirstOrDefault(runtime =>
            runtime.Enabled && string.Equals(runtime.Id, snapshot.ActiveRuntimeId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<bool> SelectRuntimeAsync(string runtimeId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_options.Runtimes.Any(runtime => runtime.Enabled &&
                    string.Equals(runtime.Id, runtimeId, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            _options.ActiveRuntimeId = runtimeId;
            await SaveUnsafeAsync(cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> UpdateRuntimeAsync(string runtimeId, RuntimeDefinition updated, CancellationToken cancellationToken)
    {
        if (!string.Equals(runtimeId, updated.Id, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(updated.Id) ||
            !Uri.TryCreate(updated.BaseUrl, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not ("http" or "https"))
        {
            return false;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var index = _options.Runtimes.FindIndex(runtime =>
                string.Equals(runtime.Id, runtimeId, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                return false;
            }

            _options.Runtimes[index] = updated;
            await SaveUnsafeAsync(cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveUnsafeAsync(CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _configPath + ".tmp";
        await File.WriteAllTextAsync(temporaryPath, JsonSerializer.Serialize(_options, JsonOptions), cancellationToken);
        File.Move(temporaryPath, _configPath, true);
    }

    private static ForgeCoreOptions Load(string path)
    {
        if (!File.Exists(path))
        {
            return CreateDefault();
        }

        try
        {
            return JsonSerializer.Deserialize<ForgeCoreOptions>(File.ReadAllText(path), JsonOptions) ?? CreateDefault();
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"ForgeCore configuration is invalid: {path}", exception);
        }
    }

    private static ForgeCoreOptions Clone(ForgeCoreOptions source) =>
        JsonSerializer.Deserialize<ForgeCoreOptions>(JsonSerializer.Serialize(source, JsonOptions), JsonOptions)
        ?? CreateDefault();

    private static ForgeCoreOptions CreateDefault() => new()
    {
        Runtimes =
        [
            new RuntimeDefinition
            {
                Id = "llama-cpp",
                DisplayName = "llama.cpp server",
                BaseUrl = "http://127.0.0.1:8080/v1",
                Notes = "Recommended default. Set ExecutablePath and Arguments to your llama-server and GGUF model."
            }
        ]
    };
}
