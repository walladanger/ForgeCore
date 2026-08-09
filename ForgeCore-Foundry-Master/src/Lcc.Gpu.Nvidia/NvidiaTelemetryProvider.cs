using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;

namespace Lcc.Gpu.Nvidia;

public class NvidiaTelemetryProvider : ITelemetryProvider
{
    private readonly ILogger<NvidiaTelemetryProvider> _logger;

    public NvidiaTelemetryProvider(ILogger<NvidiaTelemetryProvider>? logger = null)
    {
        _logger = logger ?? NullLogger<NvidiaTelemetryProvider>.Instance;
    }

    public string Name => "NvidiaTelemetryProvider";

    public async Task<IEnumerable<MetricSample>> CollectSamplesAsync(CancellationToken cancellationToken)
    {
        var samples = new List<MetricSample>();
        var rawOutput = await ExecuteNvidiaSmiAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return samples;
        }

        var timestamp = DateTime.UtcNow;
        using var reader = new StringReader(rawOutput);
        string? line;

        while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            try
            {
                var parsed = ParseSmiLine(line, timestamp);
                if (parsed != null)
                {
                    samples.AddRange(parsed);
                }
            }
            catch (Exception exception)
            {
                // A malformed row must not drop the samples parsed from the other GPUs.
                _logger.LogWarning(exception, "Could not parse nvidia-smi row: {Row}", line);
            }
        }

        return samples;
    }

    public List<MetricSample>? ParseSmiLine(string line, DateTime timestamp)
    {
        var parts = line.Split(new[] { ", " }, StringSplitOptions.None);
        if (parts.Length < 8) return null;

        var index = parts[0].Trim();
        var name = parts[1].Trim();
        var uuid = parts[2].Trim();
        
        var gpuUtilRaw = parts[3].Replace("%", "").Trim();
        var memUsedRaw = parts[4].Replace("MiB", "").Trim();
        var memTotalRaw = parts[5].Replace("MiB", "").Trim();
        var tempRaw = parts[6].Trim();
        var powerRaw = parts[7].Replace("W", "").Trim();
        var coreClockRaw = parts.Length > 8 ? parts[8].Replace("MHz", "").Trim() : "";
        var memClockRaw = parts.Length > 9 ? parts[9].Replace("MHz", "").Trim() : "";
        
        double.TryParse(gpuUtilRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double gpuUtil);
        double.TryParse(memUsedRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double memUsed);
        double.TryParse(memTotalRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double memTotal);
        double.TryParse(tempRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double temp);
        double.TryParse(powerRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double power);
        double.TryParse(coreClockRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double coreClock);
        double.TryParse(memClockRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double memClock);

        double vramUtil = memTotal > 0 ? (memUsed / memTotal) * 100.0 : 0.0;
        vramUtil = Math.Round(vramUtil, 1);

        var device = new DeviceIdentity
        {
            VendorId = "NVIDIA",
            DeviceId = uuid,
            Name = name,
            SerialNumber = $"SN-GPU-{index}-{uuid.Substring(Math.Max(0, uuid.Length - 8))}"
        };

        var samples = new List<MetricSample>
        {
            new()
            {
                MetricKey = "gpu_utilization",
                Value = gpuUtil,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "vram_utilization",
                Value = vramUtil,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "vram_used_mib",
                Value = memUsed,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "gpu_temperature",
                Value = temp,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "gpu_power_watts",
                Value = power,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "gpu_core_clock_mhz",
                Value = coreClock,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "gpu_memory_clock_mhz",
                Value = memClock,
                Timestamp = timestamp,
                DeviceIdentity = device,
                Confidence = 1.0
            }
        };

        return samples;
    }

    private async Task<string> ExecuteNvidiaSmiAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = "nvidia-smi";
            process.StartInfo.Arguments = "--query-gpu=index,name,uuid,utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw,clocks.current.graphics,clocks.current.memory --format=csv,noheader";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.CreateNoWindow = true;

            process.Start();

            var readTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var delayTask = Task.Delay(2000, cancellationToken);

            var finished = await Task.WhenAny(readTask, delayTask);
            if (finished != readTask)
            {
                process.Kill();
                _logger.LogWarning("nvidia-smi telemetry query timed out after 2 seconds.");
                return string.Empty;
            }

            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode != 0)
            {
                var error = await process.StandardError.ReadToEndAsync(cancellationToken);
                _logger.LogWarning(
                    "nvidia-smi telemetry query exited with code {ExitCode}: {Error}",
                    process.ExitCode,
                    error.Trim());
                return string.Empty;
            }

            return await readTask;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "nvidia-smi is unavailable; no GPU telemetry will be collected.");
            return string.Empty;
        }
    }
}
