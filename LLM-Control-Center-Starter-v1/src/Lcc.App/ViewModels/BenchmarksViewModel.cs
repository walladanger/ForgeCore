using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.Contracts;
using Lcc.Benchmarks;
using Lcc.Configuration;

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
    private bool _warmUpBeforeRun = true;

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

    [ObservableProperty]
    private string _seriesText = "Run a series of 2+ runs to see aggregate statistics.";

    [ObservableProperty]
    private string _detailText = "Select a run to inspect its metrics.";

    [ObservableProperty]
    private string _totalsText = "";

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

        // Honor the default model and context length configured on the
        // Safe Configuration tab, when set.
        var defaultModel = OllamaConfigurationHandler.GetCurrentEffectiveValue(OllamaConfigurationHandler.SettingSelectedModel);
        SelectedModel = Models.FirstOrDefault(m => string.Equals(m, defaultModel, StringComparison.OrdinalIgnoreCase))
                        ?? Models.FirstOrDefault();

        var defaultContext = OllamaConfigurationHandler.GetCurrentEffectiveValue(OllamaConfigurationHandler.SettingContextLength);
        if (!string.IsNullOrWhiteSpace(defaultContext))
        {
            ContextLength = defaultContext;
        }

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
        UpdateTotals();
    }

    private void UpdateTotals()
    {
        var completed = Results.Where(r => r.IsCompleted).ToList();
        if (completed.Count == 0)
        {
            TotalsText = "No completed runs recorded yet.";
            return;
        }

        double energy = completed.Sum(r => r.AttributedEnergyWattHours > 0 ? r.AttributedEnergyWattHours : r.EnergyWattHours);
        TotalsText =
            $"{completed.Count} completed run(s) · " +
            $"{completed.Average(r => r.TokensPerSecond):0.0} avg tok/s · " +
            $"{energy:0.0000} Wh attributed energy · " +
            $"{completed.Sum(r => r.EstimatedCostUsd):0.000000} USD total cost";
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

    partial void OnSelectedResultChanged(BenchmarkRunResult? value)
    {
        if (value == null)
        {
            DetailText = "Select a run to inspect its metrics.";
            return;
        }

        if (!value.IsCompleted)
        {
            DetailText = value.Status switch
            {
                BenchmarkRunStatus.Failed => $"Run {value.Id[..8]} FAILED: {value.Error}",
                _ => $"Run {value.Id[..8]} is {value.Status}."
            };
            return;
        }

        var energyLabel = value.IdleBaselineWatts.HasValue
            ? $"attributed {value.AttributedEnergyWattHours:0.0000} Wh (raw {value.EnergyWattHours:0.0000} Wh, idle baseline {value.IdleBaselineWatts:0.0} W)"
            : $"raw {value.EnergyWattHours:0.0000} Wh (no idle baseline)";

        DetailText =
            $"RUN {value.Id[..8]}  {value.DefinitionName} @ {value.Model}  (run #{value.RunNumber})\n" +
            $"{value.StartedAt:yyyy-MM-dd HH:mm:ss} UTC\n\n" +
            $"throughput   {value.TokensPerSecond:0.00} tok/s\n" +
            $"latency      {value.TimeToFirstTokenMs:0} ms ttft, {value.TotalDurationMs:0} ms total\n" +
            $"tokens       {value.GeneratedTokens} generated ({value.PromptTokens} prompt)\n" +
            $"power        avg {value.AvgPowerWatts:0.0} W, peak {value.PeakPowerWatts:0.0} W  [{value.PowerSource}]\n" +
            $"energy       {energyLabel}\n" +
            $"cost         {value.EstimatedCostUsd:0.000000} USD @ {value.RatePerKwhUsd:0.####} USD/kWh";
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
                WarmUpBeforeRun,
                _cts.Token);

            foreach (var run in runs)
            {
                Results.Insert(0, run);
            }
            SelectedResult = runs.LastOrDefault();
            StatusText = $"Completed {runs.Count} run(s). {SelectedDefinition.Name} @ {SelectedModel}";
            UpdateTotals();

            var summary = _benchmarkService.Summarize(runs);
            if (summary.HasData)
            {
                SeriesText =
                    $"SERIES SUMMARY  {summary.DefinitionName} @ {summary.Model}  ({summary.CompletedCount} run(s))\n" +
                    $"tok/s  avg {summary.AvgTokensPerSecond}  median {summary.MedianTokensPerSecond}  " +
                    $"min {summary.MinTokensPerSecond}  max {summary.MaxTokensPerSecond}  σ {summary.StdDevTokensPerSecond}\n" +
                    $"ttft avg {summary.AvgTimeToFirstTokenMs} ms   total avg {summary.AvgTotalDurationMs} ms\n" +
                    $"avg power {summary.AvgPowerWatts} W   attributed energy {summary.AvgAttributedEnergyWh} Wh/run " +
                    $"({summary.TotalAttributedEnergyWh} Wh total)\n" +
                    $"cost avg {summary.AvgCostUsd:0.000000} USD   total {summary.TotalCostUsd:0.000000} USD";
            }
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

    [RelayCommand]
    private void SummarizeSelected()
    {
        var completed = Results.Where(r => r.IsCompleted).ToList();
        if (completed.Count == 0)
        {
            SeriesText = "No completed runs to summarize.";
            return;
        }

        var anchor = SelectedResult ?? completed.FirstOrDefault();
        if (anchor == null)
        {
            SeriesText = "No completed runs to summarize.";
            return;
        }

        var group = completed
            .Where(r => r.DefinitionId == anchor.DefinitionId && r.Model == anchor.Model)
            .ToList();
        var summary = _benchmarkService.Summarize(group);

        SeriesText =
            $"SERIES SUMMARY  {summary.DefinitionName} @ {summary.Model}  ({summary.CompletedCount} run(s))\n" +
            $"tok/s  avg {summary.AvgTokensPerSecond}  median {summary.MedianTokensPerSecond}  " +
            $"min {summary.MinTokensPerSecond}  max {summary.MaxTokensPerSecond}  σ {summary.StdDevTokensPerSecond}\n" +
            $"ttft avg {summary.AvgTimeToFirstTokenMs} ms   total avg {summary.AvgTotalDurationMs} ms\n" +
            $"avg power {summary.AvgPowerWatts} W   attributed energy {summary.AvgAttributedEnergyWh} Wh/run " +
            $"({summary.TotalAttributedEnergyWh} Wh total)\n" +
            $"cost avg {summary.AvgCostUsd:0.000000} USD   total {summary.TotalCostUsd:0.000000} USD";
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var completed = Results.Where(r => r.IsCompleted).ToList();
        if (completed.Count == 0)
        {
            StatusText = "No completed runs to export.";
            return;
        }

        try
        {
            var filePath = Path.Combine(
                AppContext.BaseDirectory,
                $"benchmarks-export-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            await _benchmarkService.ExportRunsToCsvAsync(filePath, completed);
            StatusText = $"Exported {completed.Count} run(s) to {filePath}";
        }
        catch (Exception ex)
        {
            StatusText = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportJsonAsync()
    {
        var completed = Results.Where(r => r.IsCompleted).ToList();
        if (completed.Count == 0)
        {
            StatusText = "No completed runs to export.";
            return;
        }

        try
        {
            var filePath = Path.Combine(
                AppContext.BaseDirectory,
                $"benchmarks-bundle-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            await _benchmarkService.ExportRunsToJsonAsync(filePath, completed);
            StatusText = $"Exported {completed.Count} run(s) to JSON bundle: {filePath}";
        }
        catch (Exception ex)
        {
            StatusText = $"JSON export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportJsonAsync()
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow : null);
            if (topLevel == null)
            {
                StatusText = "Import cancelled: no window available.";
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import benchmark bundle",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("JSON bundle") { Patterns = new[] { "*.json" } },
                    new FilePickerFileType("All files") { Patterns = new[] { "*.*" } }
                }
            });

            if (files == null || files.Count == 0)
            {
                StatusText = "Import cancelled.";
                return;
            }

            var filePath = files[0].Path.LocalPath;
            var imported = await _benchmarkService.ImportRunsFromJsonAsync(filePath);
            StatusText = $"Imported {imported} new run(s) from {Path.GetFileName(filePath)}";
            await ReloadResultsAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Import failed: {ex.Message}";
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
