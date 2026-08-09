using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

/// <summary>
/// Shared scaffolding for runtime benchmark runners: result bookkeeping,
/// option resolution, power measurement around the generation call, and
/// failure reporting. Derived runners only implement the runtime-specific
/// generation request.
/// </summary>
public abstract class BenchmarkRunnerBase : IBenchmarkRunner
{
    private static readonly TimeSpan PowerSampleInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IdleProbeDuration = TimeSpan.FromSeconds(1.5);

    private readonly NvidiaPowerMeter _powerMeter;

    protected BenchmarkRunnerBase(NvidiaPowerMeter powerMeter)
    {
        _powerMeter = powerMeter;
    }

    public abstract string RuntimeName { get; }

    public abstract Task<List<string>> GetAvailableModelsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Issues the generation request for one benchmark run and fills the
    /// timing/token fields of <paramref name="result"/>.
    /// </summary>
    protected abstract Task GenerateAsync(
        BenchmarkRunResult result,
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        CancellationToken cancellationToken);

    /// <summary>Settings recorded on every run before the caller-supplied options.</summary>
    protected virtual IEnumerable<SettingSnapshot> GetBaseSettingsSnapshot() => Array.Empty<SettingSnapshot>();

    public async Task<BenchmarkRunResult> RunAsync(
        BenchmarkDefinition definition,
        string model,
        IReadOnlyDictionary<string, string>? options,
        CancellationToken cancellationToken)
    {
        var result = new BenchmarkRunResult
        {
            DefinitionId = definition.Id,
            DefinitionName = definition.Name,
            RuntimeName = RuntimeName,
            Model = model,
            StartedAt = DateTime.UtcNow,
            Status = BenchmarkRunStatus.Running
        };

        // Snapshot the context used for comparison validity.
        foreach (var snapshot in GetBaseSettingsSnapshot())
        {
            result.SettingsSnapshot.Add(snapshot);
        }

        if (options != null)
        {
            foreach (var (key, value) in options)
            {
                result.SettingsSnapshot.Add(new SettingSnapshot { Key = key, Value = value });
            }
        }

        try
        {
            var power = await _powerMeter.MeasureWhileAsync(
                ct => GenerateAsync(result, definition, model, options, ct),
                PowerSampleInterval,
                IdleProbeDuration,
                cancellationToken);

            result.AvgPowerWatts = power.AvgPowerWatts;
            result.PeakPowerWatts = power.PeakPowerWatts;
            result.EnergyWattHours = power.EnergyWattHours;
            result.IdleBaselineWatts = power.IdleBaselineWatts;
            result.AttributedEnergyWattHours = power.AttributedEnergyWattHours;
            result.PowerSource = power.Source == PowerSourceKind.DeviceTelemetry ? "DeviceTelemetry" : "Unknown";
            result.Status = BenchmarkRunStatus.Completed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result.Status = BenchmarkRunStatus.Failed;
            result.Error = ex.Message;
        }

        result.FinishedAt = DateTime.UtcNow;
        return result;
    }

    protected static int ResolveMaxTokens(BenchmarkDefinition definition, IReadOnlyDictionary<string, string>? options)
        => options != null && options.TryGetValue("num_predict", out var raw) && int.TryParse(raw, out var value)
            ? value
            : definition.MaxTokens ?? 128;

    protected static double ResolveTemperature(BenchmarkDefinition definition, IReadOnlyDictionary<string, string>? options)
        => options != null && options.TryGetValue("temperature", out var raw) &&
           double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : definition.Temperature ?? 0.7;

    protected static string ResolveOption(IReadOnlyDictionary<string, string>? options, string key, string fallback)
        => options != null && options.TryGetValue(key, out var value) ? value : fallback;
}
