using System.Text.RegularExpressions;

namespace ForgeCore.Server.Models;

public static partial class RuntimeDefinitionValidator
{
    private const int MaxShortTextLength = 200;
    private const int MaxPathLength = 1024;
    private const int MaxArgumentsLength = 4096;
    private const int MaxNotesLength = 2000;

    public static bool IsValid(string runtimeId, RuntimeDefinition runtime)
    {
        if (!string.Equals(runtimeId, runtime.Id, StringComparison.OrdinalIgnoreCase) || !RuntimeId().IsMatch(runtime.Id))
        {
            return false;
        }

        if (runtime.DisplayName.Length > MaxShortTextLength ||
            runtime.Type.Length > MaxShortTextLength ||
            runtime.ExecutablePath.Length > MaxPathLength ||
            runtime.WorkingDirectory.Length > MaxPathLength ||
            runtime.Arguments.Length > MaxArgumentsLength ||
            runtime.Notes.Length > MaxNotesLength)
        {
            return false;
        }

        return IsValidBaseUrl(runtime.BaseUrl) && IsValidHealthPath(runtime.HealthPath);
    }

    private static bool IsValidBaseUrl(string baseUrl) =>
        baseUrl.Length <= MaxPathLength &&
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var endpoint) &&
        endpoint.Scheme is "http" or "https" &&
        string.IsNullOrEmpty(endpoint.UserInfo);

    private static bool IsValidHealthPath(string healthPath)
    {
        if (healthPath.Length is 0 or > MaxShortTextLength || Uri.IsWellFormedUriString(healthPath, UriKind.Absolute))
        {
            return false;
        }

        // "//host" and "../" would retarget the probe away from the configured base URL.
        return !healthPath.StartsWith("//", StringComparison.Ordinal) &&
            !healthPath.Contains("..", StringComparison.Ordinal) &&
            healthPath.IndexOfAny(['\\', '?', '#']) < 0;
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex RuntimeId();
}
