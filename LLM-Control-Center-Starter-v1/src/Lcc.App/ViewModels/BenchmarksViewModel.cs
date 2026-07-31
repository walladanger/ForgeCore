using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.Contracts;
using Lcc.Benchmarks;

namespace Lcc.App.ViewModels;

public partial class BenchmarksViewModel : ViewModelBase
{
    private readonly IBenchmarkDefinitionCatalog _catalog;
    private readonly BenchmarkService _benchmarkService;
    private readonly OllamaBenchmarkRunner _runner;
    private readonly ElectricityRateService _rateService;
    private readonly BenchmarkComparisonService _comparisonService;
    private readonly CancellationTokenSource _cts = new();

    public ObservableCollection<BenchmarkDefinition> Definitions { get; } = new();
    public ObservableCollection<string> Models { get; } = new();
    public ObservableCollection<BenchmarkRunResult> Results { get; } = new();

    [ObservableProperty]
    private BenchmarkDefinition? _selectedDefinition;

    [ObservableProperty]
    private string? _selectedModel;

    [ObservableProperty]
    private int _runsToExecute = 1;

    [ObservableProperty]
    private string _contextLength = "4096";

    [ObservableProperty]
    private string _keepAlive = "5m";

    [ObservableProperty]
    private string _electricityRate = "0.15";

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private string _statusText = "Ready.";

    [ObservableProperty]
    private BenchmarkRunResult? _selectedResult;

    [ObservableProperty]
    private string _comparisonText = "Select a baseline and a comparison run to compare.";

    public BenchmarksViewModel(
        IBenchmarkDefinitionCatalog catalog,
        BenchmarkService benchmarkService,
        OllamaBenchmarkRunner runner,
        ElectricityRateService rateService,
        BenchmarkComparisonService comparisonService)
    {
        _catalog = catalog;
        _benchmarkService = benchmarkService;
        _runner = runner;
        _rateService = rateService;
        _comparisonService = comparisonService;
    }

    public async Task InitializeAsync()
    {
        var definitions = await _catalog.GetStandardDefinitionsAsync(default);
        Definitions.Clear();
        foreach (var definition in definitions)
        {
            Definitions.Add(definition);
        }
        SelectedDefinition = Definitions.FirstOrDefault();

        var models = await _runner.GetAvailableModelsAsync(default);
        Models.Clear();
        foreach (var model in models)
        {
            Models.Add(model);
        }
        SelectedModel = Models.FirstOrDefault();

        var rate = await _rateService.GetActiveRateAsync();
        if (rate != null)
        {
            ElectricityRate = rate.RatePerKwhUsd.ToString("0.00");
        }

        await ReloadResultsAsync();
    }

    private async Task ReloadResultsAsync()
    {
        var results = await _benchmarkService.GetRecentRunsAsync(50);
        Results.Clear();
        foreach (var result in results)
        {
            Results.Add(result);
        }
        SelectedResult = Results.FirstOrDefault();
    }

    private System.Collections.Generic.Dictionary<string, string> BuildOptions()
    {
        var options = new System.Collections.Generic.Dictionary<string, string>
        {
            ["context_length"] = ContextLength,
            ["keep_alive"] = KeepAlive,
            ["temperature"] = "0.7"
        };
        return options;
    }

    [RelayCommand]
    private async Task RunBenchmarkAsync()
    {
        if (SelectedDefinition == null)
        {
            StatusText = "Select a benchmark definition first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(SelectedModel))
        {
            StatusText = "No model available. Is Ollama running?";
            return;
        }

        if (double.TryParse(ElectricityRate, out var rate))
        {
            await _rateService.SetActiveRateAsync(rate, $"Manual rate ${rate:0.000}/kWh");
        }

        IsRunning = true;
        StatusText = $"Running benchmark '{SelectedDefinition.Name}' ({RunsToExecute} run(s)) on {SelectedModel}...";
        try
        {
            var runs = await _benchmarkService.RunSeriesAsync(
                SelectedDefinition,
                SelectedModel,
                BuildOptions(),
                Math.Max(1, RunsToExecute),
                _cts.Token);

            foreach (var run in runs)
            {
                Results.Insert(0, run);
            }
            SelectedResult = runs.LastOrDefault();
            StatusText = $"Completed {runs.Count} run(s). {SelectedDefinition.Name} @ {SelectedModel}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Benchmark cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Benchmark failed: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await InitializeAsync();
        StatusText = "Refreshed models and results.";
    }

    [RelayCommand]
    private void CompareSelected()
    {
        var completed = Results.Where(r => r.IsCompleted).ToList();
        if (completed.Count < 2)
        {
            ComparisonText = "Need at least two completed runs to compare.";
            return;
        }

        var baseline = completed[^2];
        var comparison = completed[0];
        var result = _comparisonService.Compare(baseline, comparison);

        if (!result.IsValid)
        {
            ComparisonText = "INVALID COMPARISON: " + string.Join("; ", result.InvalidationReasons);
            return;
        }

        ComparisonText =
            $"Baseline: {baseline.DefinitionName} @ {baseline.Model} ({baseline.TokensPerSecond} tok/s, {baseline.EnergyWattHours} Wh)\n" +
            $"Comparison: {comparison.DefinitionName} @ {comparison.Model} ({comparison.TokensPerSecond} tok/s, {comparison.EnergyWattHours} Wh)\n\n" +
            $"Tokens/sec: {result.TokensPerSecondDelta:+0.00;-0.00} ({result.TokensPerSecondPercent:+0.0;-0.0}%)  →  {result.SpeedVerdict}\n" +
            $"Time to first token: {result.TimeToFirstTokenDeltaMs:+0.0;-0.0} ms\n" +
            $"Energy: {result.EnergyDeltaWh:+0.0000;-0.0000} Wh  →  {result.EnergyVerdict}\n" +
            $"Cost: {result.CostDeltaUsd:+0.000000;-0.000000} USD\n\n" +
            $"OVERALL: {result.OverallVerdict}";
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
