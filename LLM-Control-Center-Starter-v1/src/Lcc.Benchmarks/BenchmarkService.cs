using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

public class BenchmarkService
{
    private readonly IBenchmarkRunner _runner;
    private readonly IAppDataStore _dataStore;
    private readonly ILogger<BenchmarkService> _logger;

    public BenchmarkService(
        IBenchmarkRunner runner,
        IAppDataStore dataStore,
        ILogger<BenchmarkService> logger)
    {
        _runner = runner;
        _dataStore = dataStore;
        _logger = logger;
    }

    public async Task<BenchmarkRunResult> RunAsync(
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        int runNumber,
        CancellationToken cancellationToken = default)
    {
        var result = await _runner.RunAsync(definition, model, options, cancellationToken);
        result.RunNumber = runNumber;

        // Attach cost based on the active electricity rate. When an idle
        // baseline was captured, cost reflects the energy attributable to the
        // workload; otherwise it uses the raw measured energy.
        var rate = await _dataStore.GetActiveElectricityRateAsync(cancellationToken);
        if (rate != null)
        {
            var energyKwh = (result.AttributedEnergyWattHours > 0 ? result.AttributedEnergyWattHours : result.EnergyWattHours) / 1000.0;
            result.RatePerKwhUsd = rate.RatePerKwhUsd;
            result.EstimatedCostUsd = Math.Round(energyKwh * rate.RatePerKwhUsd, 6);
        }

        await _dataStore.SaveBenchmarkRunAsync(result, cancellationToken);
        _logger.LogInformation("Benchmark {Id} for {Model} completed: {Tps} tok/s, {Energy} Wh",
            result.Id, model, result.TokensPerSecond, result.EnergyWattHours);
        return result;
    }

    public async Task<List<BenchmarkRunResult>> GetRecentRunsAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        return await _dataStore.GetBenchmarkRunsAsync(limit, cancellationToken);
    }

    /// <summary>Runs a definition N times and returns the aggregated run numbers.</summary>
    public async Task<List<BenchmarkRunResult>> RunSeriesAsync(
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        int runs,
        bool warmUp = false,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BenchmarkRunResult>();

        // Warm up: a discarded, tiny generation that forces the model into
        // memory so timed runs reflect steady-state throughput instead of the
        // one-time load cost.
        if (warmUp && !cancellationToken.IsCancellationRequested)
        {
            var warmUpDef = new BenchmarkDefinition
            {
                Id = definition.Id,
                Name = definition.Name,
                Prompt = "Hello",
                MaxTokens = 4,
                Temperature = 0.0
            };
            var warmUpOptions = options != null
                ? new Dictionary<string, string>(options) { ["num_predict"] = "4" }
                : null;
            await _runner.RunAsync(warmUpDef, model, warmUpOptions, cancellationToken);
        }

        for (int i = 1; i <= runs; i++)
        {
            if (cancellationToken.IsCancellationRequested) break;
            results.Add(await RunAsync(definition, model, options, i, cancellationToken));
        }
        return results;
    }

    /// <summary>
    /// Aggregates completed runs into a series summary. Runs must share
    /// definition/model to be aggregated meaningfully.
    /// </summary>
    public BenchmarkSeriesSummary Summarize(IEnumerable<BenchmarkRunResult> runs)
    {
        var completed = runs.Where(r => r.IsCompleted).ToList();
        var summary = new BenchmarkSeriesSummary
        {
            RunCount = runs.Count(),
            CompletedCount = completed.Count
        };

        var first = completed.FirstOrDefault();
        if (first == null)
        {
            summary.DefinitionId = runs.FirstOrDefault()?.DefinitionId ?? string.Empty;
            summary.DefinitionName = runs.FirstOrDefault()?.DefinitionName ?? string.Empty;
            summary.Model = runs.FirstOrDefault()?.Model ?? string.Empty;
            return summary;
        }

        summary.DefinitionId = first.DefinitionId;
        summary.DefinitionName = first.DefinitionName;
        summary.Model = first.Model;

        var tps = completed.Select(r => r.TokensPerSecond).OrderBy(v => v).ToList();
        summary.AvgTokensPerSecond = Math.Round(tps.Average(), 2);
        summary.MedianTokensPerSecond = Math.Round(Median(tps), 2);
        summary.MinTokensPerSecond = Math.Round(tps.Min(), 2);
        summary.MaxTokensPerSecond = Math.Round(tps.Max(), 2);
        summary.StdDevTokensPerSecond = Math.Round(StandardDeviation(tps), 2);

        summary.AvgTimeToFirstTokenMs = Math.Round(completed.Average(r => r.TimeToFirstTokenMs), 1);
        summary.AvgTotalDurationMs = Math.Round(completed.Average(r => r.TotalDurationMs), 1);
        summary.AvgPowerWatts = Math.Round(completed.Average(r => r.AvgPowerWatts), 1);

        double attributedEnergy = completed.Sum(r => r.AttributedEnergyWattHours > 0 ? r.AttributedEnergyWattHours : r.EnergyWattHours);
        summary.TotalAttributedEnergyWh = Math.Round(attributedEnergy, 4);
        summary.AvgAttributedEnergyWh = Math.Round(attributedEnergy / completed.Count, 4);

        summary.TotalCostUsd = Math.Round(completed.Sum(r => r.EstimatedCostUsd), 6);
        summary.AvgCostUsd = Math.Round(completed.Average(r => r.EstimatedCostUsd), 6);

        return summary;
    }

    private static double Median(List<double> sorted)
    {
        if (sorted.Count == 0) return 0.0;
        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2.0 : sorted[mid];
    }

    private static double StandardDeviation(List<double> values)
    {
        if (values.Count == 0) return 0.0;
        var avg = values.Average();
        var variance = values.Select(v => (v - avg) * (v - avg)).Sum() / values.Count;
        return Math.Sqrt(variance);
    }

    /// <summary>
    /// Writes completed runs to a CSV file (UTF-8 with BOM for Excel) for
    /// cross-machine cost/speed comparison. Returns the written file path.
    /// </summary>
    public async Task<string> ExportRunsToCsvAsync(
        string filePath,
        IEnumerable<BenchmarkRunResult> runs,
        CancellationToken cancellationToken = default)
    {
        var completed = runs.Where(r => r.IsCompleted).ToList();
        var header = "StartedAtUtc,Definition,Model,RunNumber,PromptTokens,GeneratedTokens,TokensPerSecond,TimeToFirstTokenMs,TotalDurationMs,AvgPowerWatts,PeakPowerWatts,IdleBaselineWatts,EnergyWh,AttributedEnergyWh,PowerSource,RatePerKwhUsd,CostUsd";
        var lines = new List<string> { header };

        foreach (var r in completed)
        {
            lines.Add(string.Join(",",
                r.StartedAt.ToString("o"),
                CsvEscape(r.DefinitionName),
                CsvEscape(r.Model),
                r.RunNumber,
                r.PromptTokens,
                r.GeneratedTokens,
                r.TokensPerSecond.ToString("0.###", CultureInfo.InvariantCulture),
                r.TimeToFirstTokenMs.ToString("0.###", CultureInfo.InvariantCulture),
                r.TotalDurationMs.ToString("0.###", CultureInfo.InvariantCulture),
                r.AvgPowerWatts.ToString("0.###", CultureInfo.InvariantCulture),
                r.PeakPowerWatts.ToString("0.###", CultureInfo.InvariantCulture),
                r.IdleBaselineWatts?.ToString("0.###", CultureInfo.InvariantCulture) ?? "",
                r.EnergyWattHours.ToString("0.######", CultureInfo.InvariantCulture),
                r.AttributedEnergyWattHours.ToString("0.######", CultureInfo.InvariantCulture),
                CsvEscape(r.PowerSource),
                r.RatePerKwhUsd.ToString("0.#######", CultureInfo.InvariantCulture),
                r.EstimatedCostUsd.ToString("0.#######", CultureInfo.InvariantCulture)));
        }

        var preamble = Encoding.UTF8.GetPreamble();
        await using (var stream = File.Create(filePath))
        {
            await stream.WriteAsync(preamble.AsMemory(), cancellationToken);
            var bytes = Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
            await stream.WriteAsync(bytes.AsMemory(), cancellationToken);
        }

        _logger.LogInformation("Exported {Count} benchmark runs to {Path}", completed.Count, filePath);
        return filePath;
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        return value;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Exports runs as a self-describing JSON bundle with machine metadata
    /// for cross-machine comparison. Returns the written file path.
    /// </summary>
    public async Task<string> ExportRunsToJsonAsync(
        string filePath,
        IEnumerable<BenchmarkRunResult> runs,
        string? machineDescription = null,
        CancellationToken cancellationToken = default)
    {
        var completed = runs.Where(r => r.IsCompleted).ToList();
        var bundle = new BenchmarkExportBundle
        {
            ExportedAtUtc = DateTime.UtcNow,
            ExporterMachineName = Environment.MachineName,
            ExporterDescription = machineDescription ?? $"Exported from {Environment.MachineName}",
            Runs = completed
        };

        var json = JsonSerializer.Serialize(bundle, JsonOptions);
        var preamble = Encoding.UTF8.GetPreamble();
        await using (var stream = File.Create(filePath))
        {
            await stream.WriteAsync(preamble.AsMemory(), cancellationToken);
            var bytes = Encoding.UTF8.GetBytes(json);
            await stream.WriteAsync(bytes.AsMemory(), cancellationToken);
        }

        _logger.LogInformation("Exported {Count} benchmark runs to JSON bundle at {Path}", completed.Count, filePath);
        return filePath;
    }

    /// <summary>
    /// Imports runs from a JSON export bundle. Runs whose IDs already exist
    /// locally are skipped (idempotent). Returns the count of newly imported runs.
    /// </summary>
    public async Task<int> ImportRunsFromJsonAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var json = await File.ReadAllTextAsync(filePath, cancellationToken);
        var bundle = JsonSerializer.Deserialize<BenchmarkExportBundle>(json, JsonOptions);
        if (bundle?.Runs == null || bundle.Runs.Count == 0)
        {
            _logger.LogWarning("Import file {Path} contained no runs", filePath);
            return 0;
        }

        var existing = await _dataStore.GetBenchmarkRunsAsync(1000, cancellationToken);
        var existingIds = existing.Select(r => r.Id).ToHashSet();

        int imported = 0;
        foreach (var run in bundle.Runs)
        {
            if (existingIds.Contains(run.Id)) continue;
            await _dataStore.SaveBenchmarkRunAsync(run, cancellationToken);
            imported++;
        }

        _logger.LogInformation(
            "Imported {Imported}/{Total} runs from {Machine} (exported {ExportedAt})",
            imported, bundle.Runs.Count, bundle.ExporterMachineName, bundle.ExportedAtUtc);
        return imported;
    }
}
