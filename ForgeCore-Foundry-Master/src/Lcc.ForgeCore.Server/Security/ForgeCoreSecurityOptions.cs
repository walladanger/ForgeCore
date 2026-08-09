using System.Net;

namespace ForgeCore.Server.Security;

public sealed class ForgeCoreSecurityOptions
{
    public const string ApiKeyHeader = "X-ForgeCore-Key";
    public const int DefaultMaxRequestBytes = 32 * 1024 * 1024;

    public required string? ApiKey { get; init; }
    public required bool LoopbackOnly { get; init; }
    public required long MaxRequestBytes { get; init; }

    public static ForgeCoreSecurityOptions Create(string listenUrls, IDictionary<string, string?> environment)
    {
        var apiKey = Trim(environment.TryGetValue("FORGECORE_API_KEY", out var key) ? key : null);
        var loopbackOnly = IsLoopbackOnly(listenUrls);
        if (!loopbackOnly && apiKey is null)
        {
            throw new InvalidOperationException(
                $"ForgeCore is configured to listen on '{listenUrls}', which is reachable from other machines. " +
                "The control-plane API can start local processes, so remote listeners require an API key. " +
                "Set FORGECORE_API_KEY, or bind to a loopback address such as http://127.0.0.1:5271.");
        }

        return new ForgeCoreSecurityOptions
        {
            ApiKey = apiKey,
            LoopbackOnly = loopbackOnly,
            MaxRequestBytes = ReadMaxRequestBytes(environment)
        };
    }

    public static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }

    private static bool IsLoopbackOnly(string listenUrls) =>
        listenUrls
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(url => Uri.TryCreate(url, UriKind.Absolute, out var parsed) && IsLoopbackHost(parsed.Host));

    private static long ReadMaxRequestBytes(IDictionary<string, string?> environment)
    {
        var configured = Trim(environment.TryGetValue("FORGECORE_MAX_REQUEST_BYTES", out var value) ? value : null);
        return long.TryParse(configured, out var bytes) && bytes > 0 ? bytes : DefaultMaxRequestBytes;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
