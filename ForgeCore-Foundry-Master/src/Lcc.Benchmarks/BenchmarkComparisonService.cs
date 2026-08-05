using System;
using System.Collections.Generic;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Compares two benchmark runs of the same definition. Guards comparison
/// validity: only runs that share definition, model, runtime and settings are
/// comparable; otherwise the verdict is Invalid.
/// </summary>
public class BenchmarkComparisonService
{
    public BenchmarkComparison Compare(BenchmarkRunResult baseline, BenchmarkRunResult comparison)
    {
        var result = new BenchmarkComparison
        {
            BaselineRunId = baseline.Id,
            ComparisonRunId = comparison.Id,
            DefinitionId = baseline.DefinitionId,
        };

        var reasons = new List<string>();
        if (!baseline.IsCompleted || !comparison.IsCompleted)
        {
            reasons.Add("One or both runs did not complete.");
        }
        if (baseline.DefinitionId != comparison.DefinitionId)
        {
            reasons.Add("Definitions differ.");
        }
        if (!string.Equals(baseline.Model, comparison.Model, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add("Models differ.");
        }
        if (baseline.RuntimeName != comparison.RuntimeName)
        {
            reasons.Add("Runtimes differ.");
        }
        if (!SnapshotsEqual(baseline.SettingsSnapshot, comparison.SettingsSnapshot))
        {
            reasons.Add("Settings snapshots differ.");
        }

        result.IsValid = reasons.Count == 0;
        result.InvalidationReasons = reasons;
        if (!result.IsValid)
        {
            result.SpeedVerdict = ComparisonVerdict.Invalid;
            result.EnergyVerdict = ComparisonVerdict.Invalid;
            result.OverallVerdict = ComparisonVerdict.Invalid;
            return result;
        }

        // Speed comparison.
        double tpsDelta = comparison.TokensPerSecond - baseline.TokensPerSecond;
        double tpsPercent = baseline.TokensPerSecond > 0
            ? (tpsDelta / baseline.TokensPerSecond) * 100.0
            : 0.0;
        result.TokensPerSecondDelta = Math.Round(tpsDelta, 2);
        result.TokensPerSecondPercent = Math.Round(tpsPercent, 1);
        result.TimeToFirstTokenDeltaMs = Math.Round(comparison.TimeToFirstTokenMs - baseline.TimeToFirstTokenMs, 1);
        result.EnergyDeltaWh = Math.Round(comparison.EnergyWattHours - baseline.EnergyWattHours, 4);
        result.CostDeltaUsd = Math.Round(comparison.EstimatedCostUsd - baseline.EstimatedCostUsd, 6);

        const double speedThresholdPct = 5.0;
        const double energyThresholdWh = 0.0005;

        result.SpeedVerdict = tpsPercent > speedThresholdPct
            ? ComparisonVerdict.Improved
            : tpsPercent < -speedThresholdPct
                ? ComparisonVerdict.Regressed
                : ComparisonVerdict.NoMaterialChange;

        result.EnergyVerdict = result.EnergyDeltaWh < -energyThresholdWh
            ? ComparisonVerdict.Improved
            : result.EnergyDeltaWh > energyThresholdWh
                ? ComparisonVerdict.Regressed
                : ComparisonVerdict.NoMaterialChange;

        // Overall: improved if either improved and neither regressed.
        if (result.SpeedVerdict == ComparisonVerdict.Regressed || result.EnergyVerdict == ComparisonVerdict.Regressed)
        {
            result.OverallVerdict = ComparisonVerdict.Regressed;
        }
        else if (result.SpeedVerdict == ComparisonVerdict.Improved || result.EnergyVerdict == ComparisonVerdict.Improved)
        {
            result.OverallVerdict = ComparisonVerdict.Improved;
        }
        else
        {
            result.OverallVerdict = ComparisonVerdict.NoMaterialChange;
        }

        return result;
    }

    private static bool SnapshotsEqual(List<SettingSnapshot> a, List<SettingSnapshot> b)
    {
        if (a.Count != b.Count) return false;
        var sortedA = new SortedDictionary<string, string>();
        var sortedB = new SortedDictionary<string, string>();
        foreach (var s in a) sortedA[s.Key] = s.Value;
        foreach (var s in b) sortedB[s.Key] = s.Value;

        foreach (var (key, value) in sortedA)
        {
            if (!sortedB.TryGetValue(key, out var other) || other != value) return false;
        }
        return true;
    }
}
