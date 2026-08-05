using System;
using System.Collections.Generic;

namespace Lcc.Contracts;

public enum BenchmarkRunStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Cancelled
}

/// <summary>
/// The immutable result of a single benchmark run.
/// </summary>
public class BenchmarkRunResult
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public BenchmarkRunStatus Status { get; set; } = BenchmarkRunStatus.Pending;

    public string DefinitionId { get; set; } = string.Empty;
    public string DefinitionName { get; set; } = string.Empty;
    public string RuntimeName { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int RunNumber { get; set; }

    // Inference metrics
    public int PromptTokens { get; set; }
    public int GeneratedTokens { get; set; }
    public double TokensPerSecond { get; set; }
    public double TimeToFirstTokenMs { get; set; }
    public double TotalDurationMs { get; set; }

    // Power metrics
    public double AvgPowerWatts { get; set; }
    public double PeakPowerWatts { get; set; }
    public double EnergyWattHours { get; set; }
    public double? IdleBaselineWatts { get; set; }
    public double AttributedEnergyWattHours { get; set; }
    public string PowerSource { get; set; } = "Unknown";

    // Cost
    public double EstimatedCostUsd { get; set; }
    public double RatePerKwhUsd { get; set; }

    // Context used for comparison validity
    public List<SettingSnapshot> SettingsSnapshot { get; set; } = new();
    public string Error { get; set; } = string.Empty;

    public bool IsCompleted => Status == BenchmarkRunStatus.Completed;
}
