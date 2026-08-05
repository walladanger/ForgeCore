using System;
using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// Aggregate statistics over a series of completed runs of one definition/model.
/// </summary>
public class BenchmarkSeriesSummary
{
    public string DefinitionId { get; set; } = string.Empty;
    public string DefinitionName { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int RunCount { get; set; }
    public int CompletedCount { get; set; }

    // Throughput
    public double AvgTokensPerSecond { get; set; }
    public double MedianTokensPerSecond { get; set; }
    public double MinTokensPerSecond { get; set; }
    public double MaxTokensPerSecond { get; set; }
    public double StdDevTokensPerSecond { get; set; }

    // Latency
    public double AvgTimeToFirstTokenMs { get; set; }
    public double AvgTotalDurationMs { get; set; }

    // Power + energy
    public double AvgPowerWatts { get; set; }
    public double AvgAttributedEnergyWh { get; set; }
    public double TotalAttributedEnergyWh { get; set; }

    // Cost
    public double AvgCostUsd { get; set; }
    public double TotalCostUsd { get; set; }

    public bool HasData => CompletedCount > 0;
}
