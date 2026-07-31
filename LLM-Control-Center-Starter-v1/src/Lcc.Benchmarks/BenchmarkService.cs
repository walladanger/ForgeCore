using System;
using System.Collections.Generic;
using System.Linq;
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

        // Attach cost based on the active electricity rate.
        var rate = await _dataStore.GetActiveElectricityRateAsync(cancellationToken);
        if (rate != null)
        {
            result.RatePerKwhUsd = rate.RatePerKwhUsd;
            result.EstimatedCostUsd = Math.Round(result.EnergyWattHours / 1000.0 * rate.RatePerKwhUsd, 6);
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
        CancellationToken cancellationToken = default)
    {
        var results = new List<BenchmarkRunResult>();
        for (int i = 1; i <= runs; i++)
        {
            if (cancellationToken.IsCancellationRequested) break;
            results.Add(await RunAsync(definition, model, options, i, cancellationToken));
        }
        return results;
    }
}
