using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Platform.Windows;

public class WindowsTelemetryProvider : ITelemetryProvider
{
    private long _lastIdleTime;
    private long _lastKernelTime;
    private long _lastUserTime;
    private bool _hasLastSample;

    public string Name => "WindowsTelemetryProvider";

    public Task<IEnumerable<MetricSample>> CollectSamplesAsync(CancellationToken cancellationToken)
    {
        var samples = new List<MetricSample>();
        var timestamp = DateTime.UtcNow;
        var deviceIdentity = new DeviceIdentity
        {
            VendorId = "GenuineIntel_or_AuthenticAMD",
            DeviceId = "SystemHost",
            Name = Environment.MachineName,
            SerialNumber = "SN-HOST-123"
        };

        // 1. CPU Telemetry
        double cpuUsage = GetCpuUtilization();
        samples.Add(new MetricSample
        {
            MetricKey = "cpu_utilization",
            Value = cpuUsage,
            Timestamp = timestamp,
            DeviceIdentity = deviceIdentity,
            Confidence = 1.0
        });

        // 2. RAM Telemetry
        double ramUsage = GetRamUtilization();
        samples.Add(new MetricSample
        {
            MetricKey = "ram_utilization",
            Value = ramUsage,
            Timestamp = timestamp,
            DeviceIdentity = deviceIdentity,
            Confidence = 1.0
        });

        return Task.FromResult<IEnumerable<MetricSample>>(samples);
    }

    private double GetCpuUtilization()
    {
        if (!WindowsSystemApi.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0.0;
        }

        long idleTicks = ConvertToFileTime(idle);
        long kernelTicks = ConvertToFileTime(kernel);
        long userTicks = ConvertToFileTime(user);

        if (!_hasLastSample)
        {
            _lastIdleTime = idleTicks;
            _lastKernelTime = kernelTicks;
            _lastUserTime = userTicks;
            _hasLastSample = true;

            // Wait briefly on first check to get a diff
            Thread.Sleep(50);
            if (!WindowsSystemApi.GetSystemTimes(out idle, out kernel, out user))
            {
                return 0.0;
            }
            idleTicks = ConvertToFileTime(idle);
            kernelTicks = ConvertToFileTime(kernel);
            userTicks = ConvertToFileTime(user);
        }

        long idleDiff = idleTicks - _lastIdleTime;
        long kernelDiff = kernelTicks - _lastKernelTime;
        long userDiff = userTicks - _lastUserTime;

        _lastIdleTime = idleTicks;
        _lastKernelTime = kernelTicks;
        _lastUserTime = userTicks;

        long totalDiff = kernelDiff + userDiff;
        if (totalDiff == 0) return 0.0;

        double utilization = (1.0 - ((double)idleDiff / totalDiff)) * 100.0;
        return Math.Round(Math.Clamp(utilization, 0.0, 100.0), 1);
    }

    private double GetRamUtilization()
    {
        var perfInfo = new WindowsSystemApi.PERFORMANCE_INFORMATION();
        perfInfo.cb = (uint)Marshal.SizeOf(perfInfo);

        if (!WindowsSystemApi.GetPerformanceInfo(out perfInfo, perfInfo.cb))
        {
            return 0.0;
        }

        double total = perfInfo.PhysicalTotal.ToUInt64();
        double available = perfInfo.PhysicalAvailable.ToUInt64();

        if (total == 0) return 0.0;

        double used = total - available;
        double utilization = (used / total) * 100.0;
        return Math.Round(Math.Clamp(utilization, 0.0, 100.0), 1);
    }

    private static long ConvertToFileTime(System.Runtime.InteropServices.ComTypes.FILETIME fileTime)
    {
        long h = fileTime.dwHighDateTime;
        return (h << 32) + (uint)fileTime.dwLowDateTime;
    }
}
