using System;
using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// A self-describing bundle of benchmark runs for cross-machine export/import.
/// Includes machine metadata so imported runs can be compared against local results.
/// </summary>
public class BenchmarkExportBundle
{
    public string ExportVersion { get; set; } = "1.0";
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public string ExporterMachineName { get; set; } = Environment.MachineName;
    public string ExporterDescription { get; set; } = string.Empty;
    public List<BenchmarkRunResult> Runs { get; set; } = new();
}
