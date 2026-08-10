using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Core.Diagnostics;

/// <summary>
/// Shared access to the nvidia-smi CSV query interface used by the telemetry,
/// inventory and power-meter providers. Every query soft-fails to an empty
/// result so a missing driver never breaks a caller.
/// </summary>
public static class NvidiaSmi
{
    public const string ExecutableName = "nvidia-smi";

    public static readonly TimeSpan DefaultQueryTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Runs nvidia-smi with the given arguments and returns stdout, or an empty
    /// string when nvidia-smi is unavailable, fails, or exceeds
    /// <paramref name="timeout"/> (no timeout is applied when it is null).
    /// </summary>
    public static async Task<string> QueryAsync(string arguments, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process();
            process.StartInfo.FileName = ExecutableName;
            process.StartInfo.Arguments = arguments;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.CreateNoWindow = true;

            process.Start();

            var readTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            if (timeout.HasValue)
            {
                var finished = await Task.WhenAny(readTask, Task.Delay(timeout.Value, cancellationToken));
                if (finished != readTask)
                {
                    process.Kill();
                    return string.Empty;
                }
            }

            await process.WaitForExitAsync(cancellationToken);
            return await readTask;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Splits a --format=csv,noheader body into rows of trimmed columns,
    /// skipping blank lines and rows with fewer than <paramref name="minColumns"/> columns.
    /// </summary>
    public static IEnumerable<string[]> EnumerateCsvRows(string output, int minColumns)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            yield break;
        }

        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var columns = SplitCsvRow(line);
            if (columns.Length < minColumns)
            {
                continue;
            }

            yield return columns;
        }
    }

    /// <summary>Splits a single CSV row into trimmed columns.</summary>
    public static string[] SplitCsvRow(string line)
    {
        var columns = line.Split(new[] { ", " }, StringSplitOptions.None);
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = columns[i].Trim();
        }

        return columns;
    }

    /// <summary>
    /// Reads column <paramref name="index"/> as an invariant-culture double,
    /// stripping the unit suffix nvidia-smi appends (for example "%" or "MiB").
    /// Missing or unparsable columns read as zero.
    /// </summary>
    public static double ReadDouble(string[] columns, int index, string? unit = null)
    {
        if (index >= columns.Length)
        {
            return 0.0;
        }

        var raw = columns[index];
        if (!string.IsNullOrEmpty(unit))
        {
            raw = raw.Replace(unit, string.Empty);
        }

        return double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0.0;
    }

    /// <summary>Builds the stable device identity ForgeCore uses for an NVIDIA GPU row.</summary>
    public static DeviceIdentity CreateDeviceIdentity(string index, string name, string uuid) => new()
    {
        VendorId = "NVIDIA",
        DeviceId = uuid,
        Name = name,
        SerialNumber = $"SN-GPU-{index}-{uuid.Substring(Math.Max(0, uuid.Length - 8))}"
    };
}
