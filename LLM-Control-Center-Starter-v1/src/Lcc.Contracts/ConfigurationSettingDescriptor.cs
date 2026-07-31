using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// Describes a single supported configuration setting.
/// </summary>
public class ConfigurationSettingDescriptor
{
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public SettingValueType ValueType { get; set; } = SettingValueType.String;
    public string? DefaultValue { get; set; }
    public string? MinValue { get; set; }
    public string? MaxValue { get; set; }
    public IReadOnlyList<string>? AllowedValues { get; set; }
    public bool RequiresRestart { get; set; }
    public SettingVerificationMethod VerificationMethod { get; set; } = SettingVerificationMethod.None;

    public bool IsValidValue(string? value, out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "Value is required.";
            return false;
        }

        if (AllowedValues is { Count: > 0 })
        {
            if (!System.Linq.Enumerable.Contains(AllowedValues, value, System.StringComparer.OrdinalIgnoreCase))
            {
                error = $"Value must be one of: {string.Join(", ", AllowedValues)}";
                return false;
            }
            return true;
        }

        switch (ValueType)
        {
            case SettingValueType.Integer:
                if (!long.TryParse(value, out long l) ||
                    (MinValue != null && l < long.Parse(MinValue)) ||
                    (MaxValue != null && l > long.Parse(MaxValue)))
                {
                    error = $"Value must be an integer between {MinValue} and {MaxValue}.";
                    return false;
                }
                break;
            case SettingValueType.Float:
                if (!double.TryParse(value, out double d) ||
                    (MinValue != null && d < double.Parse(MinValue)) ||
                    (MaxValue != null && d > double.Parse(MaxValue)))
                {
                    error = $"Value must be a number between {MinValue} and {MaxValue}.";
                    return false;
                }
                break;
            case SettingValueType.Boolean:
                if (!bool.TryParse(value, out _))
                {
                    error = "Value must be true or false.";
                    return false;
                }
                break;
        }

        return true;
    }
}
