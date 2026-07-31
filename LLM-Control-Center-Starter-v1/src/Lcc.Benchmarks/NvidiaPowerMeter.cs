using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Samples GPU board power via nvidia-smi and produces averaged power, peak
/// power and energy for an interval. Source is DeviceTelemetry (honest label).
/// </summary>
public class NvidiaPowerMeter
{
    public string MeterName => "NvidiaPowerMeter";

    /// <summary>
    /// Samples power every <paramref name="interval"/> while the measurement
    /// action runs and returns averaged/peak power plus energy in watt-hours.
    /// </summary>
    public async Task<PowerSummary> MeasureWhileAsync(
        Func<CancellationToken, Task> action,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        var readings = new List<PowerReading>();
        var started = DateTime.UtcNow;

        using var samplingCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var samplingTask = Task.Run(async () =>
        {
            while (!samplingCts.Token.IsCancellationRequested)
            {
                var power = await ReadPowerAsync(samplingCts.Token);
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

        return new PowerSummary
        {
            Readings = readings,
            SampleCount = readings.Count,
            AvgPowerWatts = Math.Round(avg, 1),
            PeakPowerWatts = Math.Round(peak, 1),
            EnergyWattHours = Math.Round(energyWh, 4),
            Source = readings.Count > 0 ? PowerSourceKind.DeviceTelemetry : PowerSourceKind.Unknown
        };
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

            var line = output.Split('\n').FirstOrDefault()?.Trim();
            if (double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var watts))
            {
                return watts;
            }
            return null;
        }
        catch
        {
            return null;
        }
    }
}

public class PowerSummary
{
    public List<PowerReading> Readings { get; set; } = new();
    public int SampleCount { get; set; }
    public double AvgPowerWatts { get; set; }
    public double PeakPowerWatts { get; set; }
    public double EnergyWattHours { get; set; }
    public PowerSourceKind Source { get; set; } = PowerSourceKind.Unknown;
}
