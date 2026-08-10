using System;
using System.Collections.Generic;
using System.Linq;
using Lcc.Contracts;

namespace Lcc.Configuration;

/// <summary>
/// Shared building blocks for <see cref="IConfigurationTransactionHandler"/>
/// implementations: descriptor lookup with the standard failure reports,
/// User-scope environment persistence, and environment readback reporting.
/// </summary>
public static class ConfigurationHandlerSupport
{
    /// <summary>
    /// Resolves the descriptor for <paramref name="settingKey"/> and validates
    /// <paramref name="requestedValue"/>. Returns false and fills
    /// <paramref name="report"/> with the Unsupported/Failed outcome when the
    /// setting is unknown or the value is invalid.
    /// </summary>
    public static bool TryValidate(
        IReadOnlyList<ConfigurationSettingDescriptor> supportedSettings,
        string settingKey,
        string requestedValue,
        ConfigurationChangeReport report,
        string unsupportedMessage,
        out ConfigurationSettingDescriptor descriptor)
    {
        var match = FindDescriptor(supportedSettings, settingKey);
        if (match == null)
        {
            report.State = ConfigurationChangeState.Unsupported;
            report.Message = unsupportedMessage;
            descriptor = null!;
            return false;
        }

        descriptor = match;
        if (!descriptor.IsValidValue(requestedValue, out var error))
        {
            report.State = ConfigurationChangeState.Failed;
            report.Message = error ?? "Invalid value.";
            return false;
        }

        return true;
    }

    public static ConfigurationSettingDescriptor? FindDescriptor(
        IReadOnlyList<ConfigurationSettingDescriptor> supportedSettings,
        string settingKey)
        => supportedSettings.FirstOrDefault(setting => setting.Key == settingKey);

    /// <summary>Persists (or clears) a User-scope environment variable.</summary>
    public static void ApplyEnvironmentVariable(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        Environment.SetEnvironmentVariable(name, string.IsNullOrWhiteSpace(value) ? null : value, EnvironmentVariableTarget.User);
    }

    /// <summary>
    /// Fills <paramref name="report"/> with the verified/saved outcome of
    /// comparing the requested value against the effective environment value.
    /// </summary>
    public static void ReportEnvironmentReadback(
        ConfigurationChangeReport report,
        string requestedValue,
        string effectiveValue,
        string verifiedMessage,
        Func<string, string, string> savedMessage)
    {
        report.SavedValue = requestedValue;
        report.EffectiveValue = effectiveValue;

        if (string.Equals(effectiveValue, requestedValue, StringComparison.OrdinalIgnoreCase))
        {
            report.VerifiedValue = effectiveValue;
            report.State = ConfigurationChangeState.Verified;
            report.Message = verifiedMessage;
        }
        else
        {
            report.State = ConfigurationChangeState.Saved;
            report.Message = savedMessage(requestedValue, effectiveValue);
        }
    }
}
