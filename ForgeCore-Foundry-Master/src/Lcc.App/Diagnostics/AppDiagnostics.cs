using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lcc.App.Diagnostics;

/// <summary>
/// Logging entry point for static and view-layer code that cannot take an injected logger.
/// Until <see cref="Configure"/> runs, messages go to standard error so early startup
/// failures are still visible instead of disappearing.
/// </summary>
public static class AppDiagnostics
{
    private static ILoggerFactory? _loggerFactory;

    public static void Configure(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public static ILogger CreateLogger(string category) =>
        _loggerFactory?.CreateLogger(category) ?? NullLogger.Instance;

    public static ILogger CreateLogger<T>() =>
        _loggerFactory?.CreateLogger<T>() ?? (ILogger)NullLogger<T>.Instance;

    public static void ReportError(string category, Exception exception, string message)
    {
        if (_loggerFactory is null)
        {
            Console.Error.WriteLine($"[{category}] {message}: {exception}");
            return;
        }

        _loggerFactory.CreateLogger(category).LogError(exception, "{Message}", message);
    }

    public static void ReportWarning(string category, Exception exception, string message)
    {
        if (_loggerFactory is null)
        {
            Console.Error.WriteLine($"[{category}] {message}: {exception.Message}");
            return;
        }

        _loggerFactory.CreateLogger(category).LogWarning(exception, "{Message}", message);
    }

    /// <summary>
    /// Observes a fire-and-forget task so a faulted background operation is logged
    /// instead of being lost as an unobserved task exception.
    /// </summary>
    public static void Observe(Task task, string category, string operation)
    {
        _ = ObserveAsync(task, category, operation);
    }

    private static async Task ObserveAsync(Task task, string category, string operation)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            CreateLogger(category).LogDebug("{Operation} was cancelled.", operation);
        }
        catch (Exception exception)
        {
            ReportError(category, exception, $"{operation} stopped because of an unhandled error.");
        }
    }
}
