using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;
using Lcc.Core.Diagnostics;

namespace Lcc.Gpu.Nvidia;

public class NvidiaTelemetryProvider : ITelemetryProvider
{
    private const string QueryArguments =
        "--query-gpu=index,name,uuid,utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw,clocks.current.graphics,clocks.current.memory --format=csv,noheader";

    public string Name => "NvidiaTelemetryProvider";

    public async Task<IEnumerable<MetricSample>> CollectSamplesAsync(CancellationToken cancellationToken)
    {
        var samples = new List<MetricSample>();
        var rawOutput = await NvidiaSmi.QueryAsync(QueryArguments, NvidiaSmi.DefaultQueryTimeout, cancellationToken);
        var timestamp = DateTime.UtcNow;

        foreach (var line in rawOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var parsed = ParseSmiLine(line, timestamp);
                if (parsed != null)
                {
                    samples.AddRange(parsed);
                }
            }
            catch
            {
                // Soft fail on parsing individual lines
            }
        }

        return samples;
    }

    public List<MetricSample>? ParseSmiLine(string line, DateTime timestamp)
    {
        var parts = NvidiaSmi.SplitCsvRow(line);
        if (parts.Length < 8) return null;

        double gpuUtil = NvidiaSmi.ReadDouble(parts, 3, "%");
        double memUsed = NvidiaSmi.ReadDouble(parts, 4, "MiB");
        double memTotal = NvidiaSmi.ReadDouble(parts, 5, "MiB");
        double temp = NvidiaSmi.ReadDouble(parts, 6);
        double power = NvidiaSmi.ReadDouble(parts, 7, "W");
        double coreClock = NvidiaSmi.ReadDouble(parts, 8, "MHz");
        double memClock = NvidiaSmi.ReadDouble(parts, 9, "MHz");

        double vramUtil = memTotal > 0 ? (memUsed / memTotal) * 100.0 : 0.0;
        vramUtil = Math.Round(vramUtil, 1);

        var device = NvidiaSmi.CreateDeviceIdentity(parts[0], parts[1], parts[2]);

        MetricSample Sample(string metricKey, double value) => new()
        {
            MetricKey = metricKey,
            Value = value,
            Timestamp = timestamp,
            DeviceIdentity = device,
            Confidence = 1.0
        };

        return new List<MetricSample>
        {
            Sample("gpu_utilization", gpuUtil),
            Sample("vram_utilization", vramUtil),
            Sample("vram_used_mib", memUsed),
            Sample("gpu_temperature", temp),
            Sample("gpu_power_watts", power),
            Sample("gpu_core_clock_mhz", coreClock),
            Sample("gpu_memory_clock_mhz", memClock)
        };
    }
}
