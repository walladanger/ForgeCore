using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Samples combined visible-GPU board power via nvidia-smi and produces
/// averaged power, peak power and energy for an interval. Source is
/// DeviceTelemetry (honest label).
/// Energy can be attributed above an idle baseline so the cost reflects the
/// workload rather than the whole-GPU idle draw.
/// </summary>
public class NvidiaPowerMeter
{
    private readonly Func<CancellationToken, Task<double?>> _powerSource;
    private readonly ILogger<NvidiaPowerMeter> _logger;

    public string MeterName => "NvidiaPowerMeter";

    public NvidiaPowerMeter(ILogger<NvidiaPowerMeter>? logger = null)
    {
        _powerSource = ReadPowerAsync;
        _logger = logger ?? NullLogger<NvidiaPowerMeter>.Instance;
    }

    /// <summary>Constructor for tests: supplies a synthetic power reader.</summary>
    public NvidiaPowerMeter(Func<CancellationToken, Task<double?>> powerSource, ILogger<NvidiaPowerMeter>? logger = null)
    {
        _powerSource = powerSource;
        _logger = logger ?? NullLogger<NvidiaPowerMeter>.Instance;
    }

    /// <summary>
    /// Samples power every <paramref name="interval"/> while the measurement
    /// action runs. If <paramref name="idleProbeDuration"/> is non-zero, an
    /// idle baseline is captured first and the attributable energy is computed
    /// as (avg - idle) over the elapsed time.
    /// </summary>
    public async Task<PowerSummary> MeasureWhileAsync(
        Func<CancellationToken, Task> action,
        TimeSpan interval,
        TimeSpan idleProbeDuration,
        CancellationToken cancellationToken)
    {
        double? idleBaseline = null;
        if (idleProbeDuration > TimeSpan.Zero)
        {
            idleBaseline = await MeasureIdleBaselineAsync(interval, idleProbeDuration, cancellationToken);
        }

        var readings = new List<PowerReading>();
        var started = DateTime.UtcNow;

        using var samplingCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var samplingTask = Task.Run(async () =>
        {
            while (!samplingCts.Token.IsCancellationRequested)
            {
                var power = await _powerSource(samplingCts.Token);
                if (power.HasValue)
                {
                    readings.Add(new PowerReading
                    {
                        Timestamp = DateTime.UtcNow,
                        PowerWatts = power.Value,
                        Source = PowerSourceKind.DeviceTelemetry,
                        MeterName = MeterName
                    });
                }

                try
                {
                    await Task.Delay(interval, samplingCts.Token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }, samplingCts.Token);

        try
        {
            await action(cancellationToken);
        }
        finally
        {
            samplingCts.Cancel();
            try { await samplingTask; } catch (OperationCanceledException) { }
        }

        var elapsed = DateTime.UtcNow - started;

        double avg = readings.Count > 0 ? readings.Average(r => r.PowerWatts) : 0.0;
        double peak = readings.Count > 0 ? readings.Max(r => r.PowerWatts) : 0.0;
        double energyWh = avg * elapsed.TotalHours;

        double attributedWh = 0.0;
        if (idleBaseline.HasValue && avg > idleBaseline.Value)
        {
            attributedWh = (avg - idleBaseline.Value) * elapsed.TotalHours;
        }

        return new PowerSummary
        {
            Readings = readings,
            SampleCount = readings.Count,
            AvgPowerWatts = Math.Round(avg, 1),
            PeakPowerWatts = Math.Round(peak, 1),
            EnergyWattHours = Math.Round(energyWh, 4),
            IdleBaselineWatts = idleBaseline.HasValue ? Math.Round(idleBaseline.Value, 1) : null,
            AttributedEnergyWattHours = Math.Round(attributedWh, 4),
            Source = readings.Count > 0 ? PowerSourceKind.DeviceTelemetry : PowerSourceKind.Unknown
        };
    }

    /// <summary>MeasureWhileAsync overload without idle baseline (back-compat).</summary>
    public Task<PowerSummary> MeasureWhileAsync(
        Func<CancellationToken, Task> action,
        TimeSpan interval,
        CancellationToken cancellationToken)
        => MeasureWhileAsync(action, interval, TimeSpan.Zero, cancellationToken);

    private async Task<double?> MeasureIdleBaselineAsync(
        TimeSpan interval,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        var readings = new List<double>();
        var end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            var power = await _powerSource(cancellationToken);
            if (power.HasValue) readings.Add(power.Value);

            try
            {
                await Task.Delay(interval, cancellationToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }

        return readings.Count > 0 ? readings.Average() : null;
    }

    public async Task<double?> ReadPowerAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = "nvidia-smi";
            process.StartInfo.Arguments = "--query-gpu=power.draw --format=csv,noheader,nounits";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.CreateNoWindow = true;
            process.Start();

            var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                _logger.LogWarning("nvidia-smi power query exited with code {ExitCode}.", process.ExitCode);
                return null;
            }

            return ParsePowerOutput(output);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "nvidia-smi is unavailable; power measurement is reported as unknown.");
            return null;
        }
    }

    /// <summary>
    /// Sums board-power readings for every visible NVIDIA GPU. Invalid or
    /// unavailable rows are ignored; null means no real power counter was
    /// reported. Summing keeps benchmark energy/cost attribution honest on
    /// multi-GPU workstations instead of silently measuring GPU 0 only.
    /// </summary>
    public static double? ParsePowerOutput(string output)
    {
        var readings = output
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Select(line => double.TryParse(
                line,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var watts)
                ? watts
                : (double?)null)
            .Where(watts => watts.HasValue && double.IsFinite(watts.Value) && watts.Value >= 0)
            .Select(watts => watts!.Value)
            .ToList();

        return readings.Count > 0 ? readings.Sum() : null;
    }
}

public class PowerSummary
{
    public List<PowerReading> Readings { get; set; } = new();
    public int SampleCount { get; set; }
    public double AvgPowerWatts { get; set; }
    public double PeakPowerWatts { get; set; }
    public double EnergyWattHours { get; set; }
    public double? IdleBaselineWatts { get; set; }
    public double AttributedEnergyWattHours { get; set; }
    public PowerSourceKind Source { get; set; } = PowerSourceKind.Unknown;
}
