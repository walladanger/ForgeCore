using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace ForgeCore.Server.Security;

public sealed class ForgeCoreSecurityMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ForgeCoreSecurityOptions _options;

    public ForgeCoreSecurityMiddleware(RequestDelegate next, ForgeCoreSecurityOptions options)
    {
        _next = next;
        _options = options;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var isControlPlane = path.StartsWithSegments("/api");
        var isProtected = isControlPlane || path.StartsWithSegments("/v1");

        if (_options.LoopbackOnly && !IsLoopbackRequest(context.Request))
        {
            await RejectAsync(context, StatusCodes.Status421MisdirectedRequest, "Unexpected Host header for a loopback listener.");
            return;
        }

        if (isControlPlane && IsCrossOriginStateChange(context.Request))
        {
            await RejectAsync(context, StatusCodes.Status403Forbidden, "Cross-origin control-plane requests are rejected.");
            return;
        }

        if (isProtected && !IsAuthorized(context.Request))
        {
            await RejectAsync(context, StatusCodes.Status401Unauthorized, "A valid ForgeCore API key is required.");
            return;
        }

        await _next(context);
    }

    public bool IsAuthorized(HttpRequest request)
    {
        if (_options.ApiKey is null)
        {
            return true;
        }

        if (Matches(request.Headers[ForgeCoreSecurityOptions.ApiKeyHeader], _options.ApiKey))
        {
            return true;
        }

        return AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var authorization) &&
            string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) &&
            Matches(authorization.Parameter, _options.ApiKey);
    }

    private static bool IsLoopbackRequest(HttpRequest request)
    {
        // A Host header pointing at an attacker-controlled name is the DNS rebinding vector against
        // localhost services, so loopback listeners only answer loopback names.
        if (!string.IsNullOrEmpty(request.Host.Host) && !ForgeCoreSecurityOptions.IsLoopbackHost(request.Host.Host))
        {
            return false;
        }

        var remote = request.HttpContext.Connection.RemoteIpAddress;
        return remote is null || System.Net.IPAddress.IsLoopback(remote);
    }

    private static bool IsCrossOriginStateChange(HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return false;
        }

        var origin = request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            return false;
        }

        return !Uri.TryCreate(origin, UriKind.Absolute, out var parsed) ||
            !string.Equals(parsed.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Matches(string? candidate, string expected)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(candidate),
            Encoding.UTF8.GetBytes(expected));
    }

    private static async Task RejectAsync(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(new
        {
            error = new
            {
                message,
                type = "forgecore_request_rejected"
            }
        });
    }
}
