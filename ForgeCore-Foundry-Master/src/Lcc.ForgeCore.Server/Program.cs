using ForgeCore.Server.Models;
using ForgeCore.Server.Services;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss ";
});

builder.Services.AddSingleton<RuntimeSupervisor>();
builder.Services.AddSingleton<InferenceTelemetryService>();
builder.Services.AddSingleton<InferenceProxy>();
builder.Services.AddHostedService<RuntimeAutoStartService>();
builder.Services.AddHttpClient("runtime-probe", client => client.Timeout = TimeSpan.FromSeconds(1));
builder.Services
    .AddHttpClient("inference", client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(3)
    });

var configStore = new ForgeCoreConfigStore(builder.Environment);
builder.WebHost.UseUrls(
    Environment.GetEnvironmentVariable("FORGECORE_URLS")
    ?? configStore.ListenUrl);
builder.Services.AddSingleton(configStore);

var app = builder.Build();

// Unhandled endpoint failures must produce a logged, structured error instead of an empty 500.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var feature = context.Features.Get<IExceptionHandlerFeature>();
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ForgeCore.Server");
    logger.LogError(feature?.Error, "Unhandled error while handling {Method} {Path}.", context.Request.Method, context.Request.Path);

    if (context.Response.HasStarted)
    {
        return;
    }

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;

    // The exception message can carry internal paths and endpoints, so it stays in the log only.
    await context.Response.WriteAsJsonAsync(new
    {
        error = new
        {
            message = "Unexpected server error. See the ForgeCore server log for details.",
            type = "forgecore_internal_error"
        }
    });
}));

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", async (
    ForgeCoreConfigStore store,
    RuntimeSupervisor supervisor,
    CancellationToken cancellationToken) =>
{
    var options = store.Snapshot();
    var active = options.Runtimes.FirstOrDefault(runtime =>
        string.Equals(runtime.Id, options.ActiveRuntimeId, StringComparison.OrdinalIgnoreCase));
    var reachable = active is not null &&
        (await supervisor.GetStatusAsync(active, true, cancellationToken)).IsReachable;
    return Results.Ok(new HealthResponse(
        "ForgeCore Foundry",
        "0.2.6",
        reachable ? "ready" : "degraded",
        options.ActiveRuntimeId,
        reachable,
        DateTimeOffset.UtcNow));
});

app.MapGet("/api/runtimes", async (
    ForgeCoreConfigStore store,
    RuntimeSupervisor supervisor,
    CancellationToken cancellationToken) =>
{
    var options = store.Snapshot();
    return Results.Ok(await supervisor.GetAllStatusesAsync(options, cancellationToken));
});

app.MapGet("/api/telemetry/inference/summary", (InferenceTelemetryService telemetry) =>
    Results.Ok(telemetry.Snapshot()));

app.MapPut("/api/runtimes/{runtimeId}", async (
    string runtimeId,
    RuntimeDefinition runtime,
    ForgeCoreConfigStore store,
    CancellationToken cancellationToken) =>
    await store.UpdateRuntimeAsync(runtimeId, runtime, cancellationToken)
        ? Results.NoContent()
        : Results.BadRequest(new { error = "Runtime ID and URL must be valid." }));

app.MapPost("/api/runtimes/{runtimeId}/select", async (
    string runtimeId,
    ForgeCoreConfigStore store,
    CancellationToken cancellationToken) =>
    await store.SelectRuntimeAsync(runtimeId, cancellationToken)
        ? Results.Ok(new { activeRuntimeId = runtimeId })
        : Results.NotFound(new { error = "Enabled runtime not found." }));

app.MapPost("/api/runtimes/{runtimeId}/start", async (
    string runtimeId,
    ForgeCoreConfigStore store,
    RuntimeSupervisor supervisor,
    CancellationToken cancellationToken) =>
{
    var runtime = store.Snapshot().Runtimes.FirstOrDefault(item =>
        string.Equals(item.Id, runtimeId, StringComparison.OrdinalIgnoreCase));
    if (runtime is null)
    {
        return Results.NotFound(new { error = "Runtime not found." });
    }

    var result = await supervisor.StartAsync(runtime, cancellationToken);
    return result.Started ? Results.Ok(result) : Results.BadRequest(result);
});

app.MapPost("/api/runtimes/{runtimeId}/stop", async (
    string runtimeId,
    RuntimeSupervisor supervisor) =>
{
    var result = await supervisor.StopAsync(runtimeId);
    return result.Stopped ? Results.Ok(result) : Results.BadRequest(result);
});

app.MapMethods("/v1/{**route}", ["GET", "POST"], async (
    string? route,
    HttpContext context,
    InferenceProxy proxy,
    CancellationToken cancellationToken) =>
{
    await proxy.ProxyAsync(context, "/" + (route ?? string.Empty).Trim('/'), cancellationToken);
});

app.MapFallbackToFile("index.html");
app.Run();

public partial class Program;
