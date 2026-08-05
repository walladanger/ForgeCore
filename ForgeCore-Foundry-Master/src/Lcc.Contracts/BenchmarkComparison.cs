using System.Collections.Generic;

namespace Lcc.Contracts;

public enum ComparisonVerdict
{
    Invalid,
    Inconclusive,
    Improved,
    Regressed,
    NoMaterialChange
}

/// <summary>
/// Compares two benchmark runs of the same definition.
/// </summary>
public class BenchmarkComparison
{
    public string BaselineRunId { get; set; } = string.Empty;
    public string ComparisonRunId { get; set; } = string.Empty;
    public string DefinitionId { get; set; } = string.Empty;
    public bool IsValid { get; set; }
    public List<string> InvalidationReasons { get; set; } = new();

    public double TokensPerSecondDelta { get; set; }
    public double TokensPerSecondPercent { get; set; }
    public double TimeToFirstTokenDeltaMs { get; set; }
    public double EnergyDeltaWh { get; set; }
    public double CostDeltaUsd { get; set; }

    public ComparisonVerdict SpeedVerdict { get; set; } = ComparisonVerdict.Inconclusive;
    public ComparisonVerdict EnergyVerdict { get; set; } = ComparisonVerdict.Inconclusive;
    public ComparisonVerdict OverallVerdict { get; set; } = ComparisonVerdict.Inconclusive;
}
