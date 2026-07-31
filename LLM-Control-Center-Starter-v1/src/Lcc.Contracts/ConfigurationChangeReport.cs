namespace Lcc.Contracts;

/// <summary>
/// Per-setting result of a configuration transaction step.
/// </summary>
public class ConfigurationChangeReport
{
    public string SettingKey { get; set; } = string.Empty;
    public string RequestedValue { get; set; } = string.Empty;
    public string? SavedValue { get; set; }
    public string? PreviousValue { get; set; }
    public string? EffectiveValue { get; set; }
    public string? VerifiedValue { get; set; }
    public ConfigurationChangeState State { get; set; } = ConfigurationChangeState.Unknown;
    public string Message { get; set; } = string.Empty;

    public ConfigurationChangeReport(string settingKey, string requestedValue)
    {
        SettingKey = settingKey;
        RequestedValue = requestedValue;
    }

    public ConfigurationChangeReport()
    {
    }
}
