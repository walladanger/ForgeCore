using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Lcc.Contracts;
using Lcc.Infrastructure;

namespace Lcc.Telemetry;

public class TelemetrySamplingService
{
    private readonly IEnumerable<ITelemetryProvider> _providers;
    private readonly DatabaseManager _databaseManager;
    private readonly ILogger<TelemetrySamplingService> _logger;
    private CancellationTokenSource? _cts;
    private Task? _runTask;

    public event Action<IEnumerable<MetricSample>>? SamplesReceived;
    public bool IsRunning => _runTask != null && !_runTask.IsCompleted;
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);

    public TelemetrySamplingService(
        IEnumerable<ITelemetryProvider> providers,
        DatabaseManager databaseManager,
        ILogger<TelemetrySamplingService> logger)
    {
        _providers = providers;
        _databaseManager = databaseManager;
        _logger = logger;
    }

    public void Start()
    {
        if (IsRunning) return;

        _logger.LogInformation("Starting telemetry sampling service with interval {Interval}", Interval);
        _cts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunLoopWithFaultLoggingAsync(_cts.Token), _cts.Token);
    }

    /// <summary>
    /// StopAsync may never be called, so a fault that ends the loop is logged here rather than
    /// staying hidden in the task until it is awaited.
    /// </summary>
    private async Task RunLoopWithFaultLoggingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RunLoopAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogCritical(exception, "Telemetry sampling loop stopped because of an unhandled error.");
            throw;
        }
    }

    public async Task StopAsync()
    {
        if (!IsRunning) return;

        _logger.LogInformation("Stopping telemetry sampling service...");
        _cts?.Cancel();
        try
        {
            if (_runTask != null)
            {
                await _runTask;
            }
        }
        catch (OperationCanceledException)
        {
            // Expected
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _runTask = null;
            _logger.LogInformation("Telemetry sampling service stopped.");
        }
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var collected = new List<MetricSample>();

            foreach (var provider in _providers)
            {
                try
                {
                    var samples = await provider.CollectSamplesAsync(cancellationToken);
                    foreach (var sample in samples)
                    {
                        // Ensure timestamp is set
                        sample.Timestamp = DateTime.UtcNow;
                        collected.Add(sample);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Error collecting samples from provider {ProviderName}", provider.Name);
                }
            }

            if (collected.Count > 0)
            {
                try
                {
                    await _databaseManager.SaveSamplesAsync(collected, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Error saving telemetry samples to database");
                }

                try
                {
                    SamplesReceived?.Invoke(collected);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error dispatching SamplesReceived event");
                }
            }

            try
            {
                await Task.Delay(Interval, cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }
}
