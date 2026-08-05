using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

/// <summary>
/// Handles safe configuration of a single runtime or agent.
/// Every step reports its own state; nothing is assumed to have worked.
/// </summary>
public interface IConfigurationTransactionHandler
{
    string HandlerName { get; }

    Task<IEnumerable<ConfigurationSettingDescriptor>> GetSupportedSettingsAsync(CancellationToken cancellationToken);

    /// <summary>Validate a requested value without changing anything.</summary>
    Task<ConfigurationChangeReport> PreflightAsync(string settingKey, string requestedValue, CancellationToken cancellationToken);

    /// <summary>Persist the requested value (file, env, registry, API).</summary>
    Task<ConfigurationChangeReport> ApplyAsync(string settingKey, string requestedValue, CancellationToken cancellationToken);

    /// <summary>Restart the minimum required component so the value can become effective.</summary>
    Task<ConfigurationChangeReport> RestartAsync(string settingKey, CancellationToken cancellationToken);

    /// <summary>Read back the effective value and mark it Verified or Failed.</summary>
    Task<ConfigurationChangeReport> ReadbackAsync(string settingKey, string requestedValue, CancellationToken cancellationToken);

    /// <summary>Restore the previous value.</summary>
    Task<ConfigurationChangeReport> RollbackAsync(string settingKey, CancellationToken cancellationToken);

    Task<bool> CheckHealthAsync(CancellationToken cancellationToken);

    Task<bool> RunSmokeInferenceAsync(CancellationToken cancellationToken);
}
