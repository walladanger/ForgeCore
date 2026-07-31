using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Gpu.Nvidia;

public class NvidiaHardwareInventoryProvider : IHardwareInventoryProvider
{
    public async Task<IEnumerable<HardwareDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        var devices = new List<HardwareDevice>();
        var rawOutput = await ExecuteNvidiaSmiInventoryAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return devices;
        }

        using var reader = new StringReader(rawOutput);
        string? line;

        while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            var parts = line.Split(new[] { ", " }, StringSplitOptions.None);
            if (parts.Length < 4) continue;

            var index = parts[0].Trim();
            var name = parts[1].Trim();
            var uuid = parts[2].Trim();
            var memTotalRaw = parts[3].Replace("MiB", "").Trim();

            long.TryParse(memTotalRaw, out long memTotalMiB);
            long totalMemoryBytes = memTotalMiB * 1024 * 1024;

            devices.Add(new HardwareDevice
            {
                Identity = new DeviceIdentity
                {
                    VendorId = "NVIDIA",
                    DeviceId = uuid,
                    Name = name,
                    SerialNumber = $"SN-GPU-{index}-{uuid.Substring(Math.Max(0, uuid.Length - 8))}"
                },
                DeviceType = "GPU",
                TotalMemoryBytes = totalMemoryBytes
            });
        }

        return devices;
    }

    private async Task<string> ExecuteNvidiaSmiInventoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = "nvidia-smi";
            process.StartInfo.Arguments = "--query-gpu=index,name,uuid,memory.total --format=csv,noheader";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.CreateNoWindow = true;

            process.Start();

            var readTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var delayTask = Task.Delay(2000, cancellationToken);

            var finished = await Task.WhenAny(readTask, delayTask);
            if (finished == readTask)
            {
                await process.WaitForExitAsync(cancellationToken);
                return await readTask;
            }
            else
            {
                process.Kill();
                return string.Empty;
            }
        }
        catch
        {
            return string.Empty;
        }
    }
}
