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

    [Fact]
    public async Task RunSeries_WarmUpRunsDiscardedGenerationBeforeTimedRuns()
    {
        var prompts = new List<string>();
        var runner = new RecordingRunner(prompts);
        var dataStore = new MemoryDataStore();
        var service = new BenchmarkService(runner, dataStore, NullLogger<BenchmarkService>.Instance);

        var def = new BenchmarkDefinition { Id = "std-short", Name = "Short", Prompt = "Real prompt", MaxTokens = 8 };
        var results = await service.RunSeriesAsync(def, "m", null, 3, warmUp: true);

        Assert.Equal(3, results.Count);
        // Warm-up generation ran first with the tiny prompt, then the 3 timed runs.
        Assert.Equal(4, prompts.Count);
        Assert.Equal("Hello", prompts[0]);
        Assert.Equal("Real prompt", prompts[1]);
        Assert.Equal(3, results.Select(r => r.RunNumber).Distinct().Count());
        Assert.DoesNotContain(0, results.Select(r => r.RunNumber));
    }

    private class RecordingRunner : IBenchmarkRunner
    {
        private readonly List<string> _prompts;
        public RecordingRunner(List<string> prompts) => _prompts = prompts;
        public string RuntimeName => "Recording";

        public Task<BenchmarkRunResult> RunAsync(BenchmarkDefinition definition, string model,
            IReadOnlyDictionary<string, string>? options, CancellationToken cancellationToken)
        {
            _prompts.Add(definition.Prompt);
            return Task.FromResult(new BenchmarkRunResult
            {
                Status = BenchmarkRunStatus.Completed,
                DefinitionId = definition.Id,
                DefinitionName = definition.Name,
                Model = model,
                TokensPerSecond = 20.0,
                TimeToFirstTokenMs = 100,
                TotalDurationMs = 1000,
                EnergyWattHours = 0.01,
                EstimatedCostUsd = 0.0001
            });
        }
    }

    private class MemoryDataStore : IAppDataStore
    {
        private readonly List<BenchmarkRunResult> _runs = new();

        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveBenchmarkRunAsync(BenchmarkRunResult run, CancellationToken ct = default) { _runs.Add(run); return Task.CompletedTask; }
        public Task<List<BenchmarkRunResult>> GetBenchmarkRunsAsync(int limit = 100, CancellationToken ct = default) => Task.FromResult(_runs);
        public Task SaveTransactionAsync(ConfigurationTransaction t, CancellationToken ct = default) => Task.CompletedTask;
        public Task<List<ConfigurationTransaction>> GetTransactionsAsync(int limit = 50, CancellationToken ct = default) => Task.FromResult(new List<ConfigurationTransaction>());
        public Task SaveProfileAsync(ProfileDefinition p, CancellationToken ct = default) => Task.CompletedTask;
        public Task<List<ProfileDefinition>> GetProfilesAsync(CancellationToken ct = default) => Task.FromResult(new List<ProfileDefinition>());
        public Task<ProfileDefinition?> GetActiveProfileAsync(CancellationToken ct = default) => Task.FromResult<ProfileDefinition?>(null);
        public Task SetActiveProfileAsync(string profileId, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteProfileAsync(string profileId, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveAuditEntryAsync(AuditLogEntry e, CancellationToken ct = default) => Task.CompletedTask;
        public Task<List<AuditLogEntry>> GetAuditEntriesAsync(int limit = 200, CancellationToken ct = default) => Task.FromResult(new List<AuditLogEntry>());
        public Task SaveElectricityRateAsync(ElectricityRateProfile r, CancellationToken ct = default) => Task.CompletedTask;
        public Task<ElectricityRateProfile?> GetActiveElectricityRateAsync(CancellationToken ct = default) => Task.FromResult<ElectricityRateProfile?>(null);
    }

    [Fact]
    public async Task ExportRunsToJsonAsync_WritesValidBundle()
    {
        var runs = new List<BenchmarkRunResult>
        {
            Run("id1", "std-short", "qwen3:0.6b", 25.0, 120, 0.002, 0.00005),
            Run("id2", "std-short", "qwen3:0.6b", 27.0, 110, 0.002, 0.00005),
        };

        var service = new BenchmarkService(NullRunner, null!, NullLogger<BenchmarkService>.Instance);
        var path = Path.Combine(Path.GetTempPath(), $"lcc-bundle-{Guid.NewGuid()}.json");
        try
        {
            await service.ExportRunsToJsonAsync(path, runs, "Test Machine");
            var json = await File.ReadAllTextAsync(path);

            Assert.Contains("id1", json);
            Assert.Contains("id2", json);
            Assert.Contains("Test Machine", json);
            Assert.Contains("qwen3:0.6b", json);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ImportRunsFromJsonAsync_LoadsNewRunsAndSkipsDuplicates()
    {
        var dataStore = new MemoryDataStore();
        var service = new BenchmarkService(NullRunner, dataStore, NullLogger<BenchmarkService>.Instance);

        // Pre-populate one existing run
        var existing = Run("existing-id", "std-short", "qwen3:0.6b", 10.0, 500, 0.01, 0.001);
        await dataStore.SaveBenchmarkRunAsync(existing);

        // Create a bundle with the existing run + one new run
        var bundle = new BenchmarkExportBundle
        {
            ExporterMachineName = "Other-PC",
            Runs = new List<BenchmarkRunResult>
            {
                existing,  // duplicate
                Run("new-id", "std-medium", "llama3:8b", 35.0, 200, 0.005, 0.0005)
            }
        };
        var bundlePath = Path.Combine(Path.GetTempPath(), $"lcc-import-{Guid.NewGuid()}.json");
        try
        {
            // Use the same CamelCase naming as the service's import deserializer
            var json = System.Text.Json.JsonSerializer.Serialize(bundle, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });
            await File.WriteAllTextAsync(bundlePath, json);

            var imported = await service.ImportRunsFromJsonAsync(bundlePath);

            Assert.Equal(1, imported);  // only the new run
            var allRuns = await dataStore.GetBenchmarkRunsAsync(100);
            Assert.Equal(2, allRuns.Count);
        }
        finally
        {
            File.Delete(bundlePath);
        }
    }

    [Fact]
    public async Task ImportRunsFromJsonAsync_EmptyBundle_ReturnsZero()
    {
        var service = new BenchmarkService(NullRunner, new MemoryDataStore(), NullLogger<BenchmarkService>.Instance);
        var bundlePath = Path.Combine(Path.GetTempPath(), $"lcc-empty-{Guid.NewGuid()}.json");
        try
        {
            var bundle = new BenchmarkExportBundle { Runs = new List<BenchmarkRunResult>() };
            var json = System.Text.Json.JsonSerializer.Serialize(bundle, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });
            await File.WriteAllTextAsync(bundlePath, json);

            var imported = await service.ImportRunsFromJsonAsync(bundlePath);

            Assert.Equal(0, imported);
        }
        finally
        {
            File.Delete(bundlePath);
        }
    }

    private class NullBenchmarkRunner : IBenchmarkRunner
    {
        public string RuntimeName => "Null";
        public Task<BenchmarkRunResult> RunAsync(BenchmarkDefinition definition, string model,
            IReadOnlyDictionary<string, string>? options, CancellationToken cancellationToken)
            => Task.FromResult(new BenchmarkRunResult { Status = BenchmarkRunStatus.Failed });
    }
}
