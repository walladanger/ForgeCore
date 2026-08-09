using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;
using Lcc.Core.Diagnostics;

namespace Lcc.Gpu.Nvidia;

public class NvidiaHardwareInventoryProvider : IHardwareInventoryProvider
{
    private const string QueryArguments = "--query-gpu=index,name,uuid,memory.total --format=csv,noheader";

    public async Task<IEnumerable<HardwareDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        var devices = new List<HardwareDevice>();
        var rawOutput = await NvidiaSmi.QueryAsync(QueryArguments, NvidiaSmi.DefaultQueryTimeout, cancellationToken);

        foreach (var columns in NvidiaSmi.EnumerateCsvRows(rawOutput, 4))
        {
            long memTotalMiB = (long)NvidiaSmi.ReadDouble(columns, 3, "MiB");

            devices.Add(new HardwareDevice
            {
                Identity = NvidiaSmi.CreateDeviceIdentity(columns[0], columns[1], columns[2]),
                DeviceType = "GPU",
                TotalMemoryBytes = memTotalMiB * 1024 * 1024
            });
        }

        return devices;
    }
}
