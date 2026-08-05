using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Platform.Windows;

public class WindowsHardwareInventoryProvider : IHardwareInventoryProvider
{
    public Task<IEnumerable<HardwareDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        var devices = new List<HardwareDevice>();

        // CPU Info
        devices.Add(new HardwareDevice
        {
            Identity = new DeviceIdentity
            {
                VendorId = "GenuineIntel_or_AuthenticAMD",
                DeviceId = "SystemCPU",
                Name = GetCpuName(),
                SerialNumber = "SN-CPU-HOST"
            },
            DeviceType = "CPU",
            TotalMemoryBytes = 0
        });

        // RAM Info
        devices.Add(new HardwareDevice
        {
            Identity = new DeviceIdentity
            {
                VendorId = "SystemMemory",
                DeviceId = "SystemRAM",
                Name = "Physical Memory",
                SerialNumber = "SN-RAM-HOST"
            },
            DeviceType = "RAM",
            TotalMemoryBytes = GetTotalRamBytes()
        });

        return Task.FromResult<IEnumerable<HardwareDevice>>(devices);
    }

    private string GetCpuName()
    {
        var arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "x64";
        var cores = Environment.ProcessorCount;
        return $"Host CPU ({arch}, {cores} logical processors)";
    }

    private long GetTotalRamBytes()
    {
        var perfInfo = new WindowsSystemApi.PERFORMANCE_INFORMATION();
        perfInfo.cb = (uint)Marshal.SizeOf(perfInfo);

        if (WindowsSystemApi.GetPerformanceInfo(out perfInfo, perfInfo.cb))
        {
            return (long)perfInfo.PhysicalTotal.ToUInt64() * (long)perfInfo.PageSize.ToUInt64();
        }
        return 0;
    }
}
