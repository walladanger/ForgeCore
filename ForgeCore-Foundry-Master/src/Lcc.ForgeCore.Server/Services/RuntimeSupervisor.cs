using System.Collections.Concurrent;
using System.Diagnostics;
using ForgeCore.Server.Models;

namespace ForgeCore.Server.Services;

public sealed class RuntimeSupervisor : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Process> _managedProcesses = new(StringComparer.OrdinalIgnoreCase);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<RuntimeSupervisor> _logger;

    public RuntimeSupervisor(IHttpClientFactory httpClientFactory, ILogger<RuntimeSupervisor> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<RuntimeStatus> GetStatusAsync(
        RuntimeDefinition runtime,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var process = GetRunningProcess(runtime.Id);
        var reachable = await IsReachableAsync(runtime, cancellationToken);
        var status = reachable ? "Ready" : process is not null ? "Starting or unhealthy" : "Offline";
        return new RuntimeStatus(
            runtime,
            isActive,
            reachable,
            process is not null,
            process?.Id,
            status,
            DateTimeOffset.UtcNow);
    }

    public async Task<IReadOnlyList<RuntimeStatus>> GetAllStatusesAsync(
        ForgeCoreOptions options,
        CancellationToken cancellationToken)
    {
        var checks = options.Runtimes.Select(runtime => GetStatusAsync(
            runtime,
            string.Equals(runtime.Id, options.ActiveRuntimeId, StringComparison.OrdinalIgnoreCase),
            cancellationToken));
        return await Task.WhenAll(checks);
    }

    public async Task<(bool Started, string Message)> StartAsync(
        RuntimeDefinition runtime,
        CancellationToken cancellationToken)
    {
        if (await IsReachableAsync(runtime, cancellationToken))
        {
            return (true, "Runtime is already reachable.");
        }

        if (GetRunningProcess(runtime.Id) is not null)
        {
            return (true, "Runtime process is already running.");
        }

        if (string.IsNullOrWhiteSpace(runtime.ExecutablePath))
        {
            return (false, "ExecutablePath is not configured.");
        }

        var executablePath = Environment.ExpandEnvironmentVariables(runtime.ExecutablePath);
        if (!Path.IsPathRooted(executablePath))
        {
            executablePath = Path.GetFullPath(executablePath, AppContext.BaseDirectory);
        }

        if (!File.Exists(executablePath))
        {
            return (false, $"Executable not found: {executablePath}");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            Arguments = Environment.ExpandEnvironmentVariables(runtime.Arguments),
            WorkingDirectory = ResolveWorkingDirectory(runtime, executablePath),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, eventArgs) => LogRuntimeLine(runtime.Id, eventArgs.Data, false);
        process.ErrorDataReceived += (_, eventArgs) => LogRuntimeLine(runtime.Id, eventArgs.Data, true);
        process.Exited += (_, _) => RemoveProcess(runtime.Id, process);

        try
        {
            if (!process.Start())
            {
                process.Dispose();
                return (false, "The runtime process did not start.");
            }

            if (!_managedProcesses.TryAdd(runtime.Id, process))
            {
                process.Kill(true);
                process.Dispose();
                return (false, "Another start operation won the race.");
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return (true, $"Started process {process.Id}.");
        }
        catch (Exception exception)
        {
            process.Dispose();
            _logger.LogError(exception, "Failed to start runtime {RuntimeId}", runtime.Id);
            return (false, exception.Message);
        }
    }

    public async Task<(bool Stopped, string Message)> StopAsync(string runtimeId)
    {
        if (!_managedProcesses.TryRemove(runtimeId, out var process))
        {
            return (false, "ForgeCore does not own a running process for this runtime.");
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                await process.WaitForExitAsync();
            }

            return (true, "Runtime stopped.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to stop runtime {RuntimeId}", runtimeId);
            return (false, exception.Message);
        }
        finally
        {
            process.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var runtimeId in _managedProcesses.Keys)
        {
            await StopAsync(runtimeId);
        }
    }

    private async Task<bool> IsReachableAsync(RuntimeDefinition runtime, CancellationToken cancellationToken)
    {
        if (!runtime.Enabled || !Uri.TryCreate(runtime.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return false;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(750));
            var client = _httpClientFactory.CreateClient("runtime-probe");
            var healthUri = new Uri(baseUri.ToString().TrimEnd('/') + "/" + runtime.HealthPath.TrimStart('/'));
            using var response = await client.GetAsync(healthUri, timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Health probe for runtime {RuntimeId} failed.", runtime.Id);
            return false;
        }
    }

    private Process? GetRunningProcess(string runtimeId)
    {
        if (!_managedProcesses.TryGetValue(runtimeId, out var process))
        {
            return null;
        }

        if (!process.HasExited)
        {
            return process;
        }

        RemoveProcess(runtimeId, process);
        return null;
    }

    private static string ResolveWorkingDirectory(RuntimeDefinition runtime, string executablePath)
    {
        if (!string.IsNullOrWhiteSpace(runtime.WorkingDirectory))
        {
            return Environment.ExpandEnvironmentVariables(runtime.WorkingDirectory);
        }

        return Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory;
    }

    private void LogRuntimeLine(string runtimeId, string? line, bool isError)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        if (isError)
        {
            _logger.LogWarning("[{RuntimeId}] {Line}", runtimeId, line);
        }
        else
        {
            _logger.LogInformation("[{RuntimeId}] {Line}", runtimeId, line);
        }
    }

    private void RemoveProcess(string runtimeId, Process process)
    {
        _managedProcesses.TryRemove(new KeyValuePair<string, Process>(runtimeId, process));
        process.Dispose();
    }
}
