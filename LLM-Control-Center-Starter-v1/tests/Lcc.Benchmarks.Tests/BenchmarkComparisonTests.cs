using System;
using System.Collections.Generic;
using Lcc.Contracts;
using Lcc.Benchmarks;

namespace Lcc.Benchmarks.Tests;

public class BenchmarkComparisonTests
{
    private static BenchmarkRunResult Run(string id, string definitionId, string model,
        double tps, double ttft, double energyWh, double costUsd,
        List<SettingSnapshot>? snapshots = null)
    {
        return new BenchmarkRunResult
        {
            Id = id,
            DefinitionId = definitionId,
            DefinitionName = "Test",
            RuntimeName = "Ollama",
            Model = model,
            Status = BenchmarkRunStatus.Completed,
            TokensPerSecond = tps,
            TimeToFirstTokenMs = ttft,
            EnergyWattHours = energyWh,
            EstimatedCostUsd = costUsd,
            SettingsSnapshot = snapshots ?? new List<SettingSnapshot>
            {
                new() { Key = "context_length", Value = "4096" }
            }
        };
    }

    [Fact]
    public void Compare_SameContextAndImprovedSpeed_IsImproved()
    {
        var baseline = Run("a", "std-medium", "qwen3:0.6b", 20.0, 500, 0.0100, 0.001);
        var comparison = Run("b", "std-medium", "qwen3:0.6b", 30.0, 400, 0.0090, 0.001);
        var service = new BenchmarkComparisonService();

        var result = service.Compare(baseline, comparison);

        Assert.True(result.IsValid);
        Assert.Equal(ComparisonVerdict.Improved, result.SpeedVerdict);
        Assert.Equal(ComparisonVerdict.Improved, result.OverallVerdict);
        Assert.Equal(50.0, result.TokensPerSecondPercent, 0);
    }

    [Fact]
    public void Compare_RegressedSpeed_IsRegressed()
    {
        var baseline = Run("a", "std-medium", "qwen3:0.6b", 30.0, 400, 0.0090, 0.001);
        var comparison = Run("b", "std-medium", "qwen3:0.6b", 20.0, 500, 0.0100, 0.001);
        var service = new BenchmarkComparisonService();

        var result = service.Compare(baseline, comparison);

        Assert.True(result.IsValid);
        Assert.Equal(ComparisonVerdict.Regressed, result.SpeedVerdict);
        Assert.Equal(ComparisonVerdict.Regressed, result.OverallVerdict);
    }

    [Fact]
    public void Compare_DifferentModels_IsInvalid()
    {
        var baseline = Run("a", "std-medium", "qwen3:0.6b", 20.0, 500, 0.01, 0.001);
        var comparison = Run("b", "std-medium", "other-model", 30.0, 400, 0.009, 0.001);
        var service = new BenchmarkComparisonService();

        var result = service.Compare(baseline, comparison);

        Assert.False(result.IsValid);
        Assert.Equal(ComparisonVerdict.Invalid, result.OverallVerdict);
        Assert.NotEmpty(result.InvalidationReasons);
    }

    [Fact]
    public void Compare_DifferentSettingsSnapshots_IsInvalid()
    {
        var baseline = Run("a", "std-medium", "qwen3:0.6b", 20.0, 500, 0.01, 0.001,
            new List<SettingSnapshot> { new() { Key = "context_length", Value = "4096" } });
        var comparison = Run("b", "std-medium", "qwen3:0.6b", 30.0, 400, 0.009, 0.001,
            new List<SettingSnapshot> { new() { Key = "context_length", Value = "8192" } });
        var service = new BenchmarkComparisonService();

        var result = service.Compare(baseline, comparison);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Compare_SmallDelta_IsNoMaterialChange()
    {
        var baseline = Run("a", "std-medium", "qwen3:0.6b", 25.0, 500, 0.0100, 0.001);
        var comparison = Run("b", "std-medium", "qwen3:0.6b", 25.5, 495, 0.0101, 0.001);
        var service = new BenchmarkComparisonService();

        var result = service.Compare(baseline, comparison);

        Assert.True(result.IsValid);
        Assert.Equal(ComparisonVerdict.NoMaterialChange, result.SpeedVerdict);
        Assert.Equal(ComparisonVerdict.NoMaterialChange, result.OverallVerdict);
    }

    [Fact]
    public async Task BenchmarkCatalog_ReturnsStandardDefinitions()
    {
        var catalog = new BenchmarkDefinitionCatalog();
        var definitions = await catalog.GetStandardDefinitionsAsync(System.Threading.CancellationToken.None);

        Assert.Equal(3, System.Linq.Enumerable.Count(definitions));
    }
}
