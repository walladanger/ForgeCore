using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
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

    [Fact]
    public void Summarize_ComputesThroughputStatsAcrossRuns()
    {
        var runs = new List<BenchmarkRunResult>
        {
            Run("1", "std-medium", "qwen3:0.6b", 10.0, 500, 0.0100, 0.001),
            Run("2", "std-medium", "qwen3:0.6b", 20.0, 400, 0.0090, 0.001),
            Run("3", "std-medium", "qwen3:0.6b", 30.0, 300, 0.0110, 0.001),
        };
        var service = new BenchmarkService(NullRunner, null!, NullLogger<BenchmarkService>.Instance);

        var summary = service.Summarize(runs);

        Assert.True(summary.HasData);
        Assert.Equal(3, summary.CompletedCount);
        Assert.Equal(20.0, summary.AvgTokensPerSecond, 1);
        Assert.Equal(20.0, summary.MedianTokensPerSecond, 1);
        Assert.Equal(10.0, summary.MinTokensPerSecond, 1);
        Assert.Equal(30.0, summary.MaxTokensPerSecond, 1);
        Assert.Equal(0.0100, summary.AvgAttributedEnergyWh, 3);
    }

    [Fact]
    public async Task ExportRunsToCsvAsync_WritesHeaderAndRows()
    {
        var runs = new List<BenchmarkRunResult>
        {
            Run("1", "std-short", "qwen3:0.6b", 25.0, 120, 0.002, 0.00005),
            Run("2", "std-short", "qwen3:0.6b", 27.0, 110, 0.002, 0.00005),
        };
        runs[0].AttributedEnergyWattHours = 0.0015;
        runs[1].AttributedEnergyWattHours = 0.0014;
        runs[0].IdleBaselineWatts = 30.0;
        runs[1].IdleBaselineWatts = 31.0;

        var service = new BenchmarkService(NullRunner, null!, NullLogger<BenchmarkService>.Instance);
        var path = Path.Combine(Path.GetTempPath(), $"lcc-export-{Guid.NewGuid()}.csv");
        try
        {
            await service.ExportRunsToCsvAsync(path, runs);
            var lines = await File.ReadAllLinesAsync(path);

            Assert.Contains("TokensPerSecond,", lines[0]);
            Assert.Equal(3, lines.Length);
            Assert.Contains("qwen3:0.6b", lines[1]);
            Assert.Contains("0.0015", lines[1]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Summarize_SkipsFailedRuns()
    {
        var good = Run("1", "std-short", "qwen3:0.6b", 25.0, 120, 0.002, 0.00005);
        var bad = Run("2", "std-short", "qwen3:0.6b", 0.0, 0, 0.002, 0.00005);
        bad.Status = BenchmarkRunStatus.Failed;

        var service = new BenchmarkService(NullRunner, null!, NullLogger<BenchmarkService>.Instance);
        var summary = service.Summarize(new List<BenchmarkRunResult> { good, bad });

        Assert.Equal(2, summary.RunCount);
        Assert.Equal(1, summary.CompletedCount);
    }

    private static readonly IBenchmarkRunner NullRunner = new NullBenchmarkRunner();

    private class NullBenchmarkRunner : IBenchmarkRunner
    {
        public string RuntimeName => "Null";
        public Task<BenchmarkRunResult> RunAsync(BenchmarkDefinition definition, string model,
            IReadOnlyDictionary<string, string>? options, CancellationToken cancellationToken)
            => Task.FromResult(new BenchmarkRunResult { Status = BenchmarkRunStatus.Failed });
    }
}
