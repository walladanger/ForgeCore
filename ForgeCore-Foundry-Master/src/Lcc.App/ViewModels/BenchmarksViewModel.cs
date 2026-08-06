using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.App;
using Lcc.Contracts;
using Lcc.Benchmarks;
using Lcc.Configuration;

namespace Lcc.App.ViewModels;

public partial class BenchmarksViewModel : ViewModelBase
{
    private readonly IBenchmarkDefinitionCatalog _catalog;
    private readonly BenchmarkService _benchmarkService;
    private readonly ForgeCoreOpenAiBenchmarkRunner _runner;
    private readonly ElectricityRateService _rateService;
    private readonly BenchmarkComparisonService _comparisonService;
    private readonly CancellationTokenSource _cts = new();

    public ObservableCollection<BenchmarkDefinition> Definitions { get; } = new();
    public ObservableCollection<string> Models { get; } = new();
    public ObservableCollection<BenchmarkRunResult> Results { get; } = new();
    public ObservableCollection<BenchmarkPanelItem> BenchmarkPanels { get; } = new();
    public ObservableCollection<BenchmarkRunResult> ComparableRuns { get; } = new();
    public ObservableCollection<ForgeCoreBenchResultRow> ForgeCoreResults { get; } = new();
    public ObservableCollection<string> ForgeCoreProfiles { get; } = new()
    {
        "smoke",
        "hardware",
        "graphics",
        "llm-smoke",
        "llm-serving",
        "llm-context",
        "llm-reliability",
        "diffusion",
        "soak",
        "full"
    };
    public ObservableCollection<string> ComparisonMetrics { get; } = new()
    {
        "Full decision",
        "Speed",
        "Latency",
        "Energy",
        "Cost",
        "Reliability",
        "Raw details"
    };

    public ObservableCollection<string> DataViews { get; } = new()
    {
        "Side by side",
        "Delta view",
        "Series summary",
        "Trend table",
        "Run details"
    };

    [ObservableProperty]
    private BenchmarkDefinition? _selectedDefinition;

    [ObservableProperty]
    private string _selectedDefinitionDetail = "Select a benchmark definition to see what it measures.";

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
    private BenchmarkRunResult? _baselineRun;

    [ObservableProperty]
    private BenchmarkRunResult? _comparisonRun;

    [ObservableProperty]
    private string _selectedComparisonMetric = "Full decision";

    [ObservableProperty]
    private string _selectedDataView = "Side by side";

    [ObservableProperty]
    private string _comparisonText = "Select a baseline and a comparison run to compare.";

    [ObservableProperty]
    private string _seriesText = "Run a series of 2+ runs to see aggregate statistics.";

    [ObservableProperty]
    private string _detailText = "Select a run to inspect its metrics.";

    [ObservableProperty]
    private string _totalsText = "";

    [ObservableProperty]
    private string _selectedForgeCoreProfile = "smoke";

    [ObservableProperty]
    private string _forgeCoreProfileDetail =
        "Fast CPU and RAM health check. This is the safest first run because it avoids external services and optional third-party tools.";

    [ObservableProperty]
    private string _forgeCoreEndpoint = "http://127.0.0.1:5271/v1";

    [ObservableProperty]
    private string _forgeCoreModel = "";

    [ObservableProperty]
    private string _forgeCoreOutputDirectory = $".\\verification-runs\\{AppVersion.FilePrefix}";

    [ObservableProperty]
    private string _forgeCorePythonPath = "";

    [ObservableProperty]
    private string _benchmarkPageGuide =
        "Benchmarks answer two questions: how fast a local model responds, and how healthy the machine is while it runs. ForgeCore Quick Bench tests one local model through the ForgeCore Server /v1 endpoint and saves history here. ForgeCore Bench runs a broader system suite and writes run.json/report.html files.";

    [ObservableProperty]
    private string _distributionGuideText =
        "For another user's setup: install ForgeCore Bench beside the app or set FORGECORE_BENCH_HOME, configure Ollama or an OpenAI-compatible endpoint, then use Doctor first. Optional tools such as Blender, llama.cpp, Phoronix, and OllamaDiffuser should show as setup needs instead of breaking unrelated tests.";

    [ObservableProperty]
    private string _ollamaQuickBenchGuideText =
        "Requires a reachable ForgeCore Server /v1 endpoint and a selected model that accepts chat completions. Results are stored in the app database and appear in Benchmark Results. A failed row means the button worked but the active runtime rejected or failed the benchmark request.";

    [ObservableProperty]
    private string _forgeCoreSetupGuideText =
        "ForgeCore Bench runs through the installed Python wheel. It is portable across machines when the wheel is installed in a venv and FORGECORE_BENCH_HOME points to that folder.";

    [ObservableProperty]
    private string _resultsGuideText =
        "This history is for ForgeCore Quick Bench runs: speed, first-token delay, energy, and estimated cost through the local /v1 endpoint. ForgeCore Bench results appear in the ForgeCore panel above and in its report window.";

    [ObservableProperty]
    private bool _isForgeCoreRunning;

    [ObservableProperty]
    private string _forgeCoreStatusText = "ForgeCore Bench is ready.";

    [ObservableProperty]
    private string _forgeCoreOutput = "";

    [ObservableProperty]
    private string _lastForgeCoreReportPath = "";

    [ObservableProperty]
    private string _lastForgeCoreRunJsonPath = "";

    [ObservableProperty]
    private string _forgeCoreSummaryText = "Run a ForgeCore Bench profile to see individual test results here.";

    [ObservableProperty]
    private IBrush _ollamaPanelBorderBrush = new SolidColorBrush(Color.Parse("#232A36"));

    [ObservableProperty]
    private Thickness _ollamaPanelBorderThickness = new(1);

    [ObservableProperty]
    private IBrush _forgeCorePanelBorderBrush = new SolidColorBrush(Color.Parse("#232A36"));

    [ObservableProperty]
    private Thickness _forgeCorePanelBorderThickness = new(1);

    [ObservableProperty]
    private IBrush _resultsPanelBorderBrush = new SolidColorBrush(Color.Parse("#232A36"));

    [ObservableProperty]
    private Thickness _resultsPanelBorderThickness = new(1);

    [ObservableProperty]
    private string _activeLaneText = "No benchmark lane is active yet. Press Run, Doctor, or Run Profile to highlight the lane and start collecting results.";

    [ObservableProperty]
    private BenchmarkPanelItem? _selectedBenchmarkPanel;

    public BenchmarksViewModel(
        IBenchmarkDefinitionCatalog catalog,
        BenchmarkService benchmarkService,
        ForgeCoreOpenAiBenchmarkRunner runner,
        ElectricityRateService rateService,
        BenchmarkComparisonService comparisonService)
    {
        _catalog = catalog;
        _benchmarkService = benchmarkService;
        _runner = runner;
        _rateService = rateService;
        _comparisonService = comparisonService;
        BuildBenchmarkPanels();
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
        var defaultModel = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(ForgeCoreServerConfigurationHandler.SettingSelectedModel);
        SelectedModel = Models.FirstOrDefault(m => string.Equals(m, defaultModel, StringComparison.OrdinalIgnoreCase))
                        ?? Models.FirstOrDefault();

        var defaultContext = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue("context_length");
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
        UpdateForgeCoreReadiness();
        UpdateSelectedDefinitionDetail();
        LoadLatestForgeCoreRunIfAvailable();
    }

    private void BuildBenchmarkPanels()
    {
        BenchmarkPanels.Clear();
        BenchmarkPanels.Add(new BenchmarkPanelItem(
            "ollama-short",
            "Short generation",
            "ForgeCore Quick Bench",
            "Fast model smoke test for basic generation speed and startup responsiveness.",
            "Tokens/sec, time to first token, total latency, generated tokens, GPU power, energy, and estimated cost.",
            "Requires ForgeCore Server to be reachable and at least one active runtime model that accepts /v1 chat completion requests.",
            "Stores immutable run rows in this app's local database. Exports CSV or JSON bundles for sharing.",
            "Cloud or locked models can return authorization errors. Empty model lists usually mean ForgeCore Server or its active runtime is offline.",
            "Run"));
        BenchmarkPanels.Add(new BenchmarkPanelItem(
            "ollama-medium",
            "Medium generation",
            "ForgeCore Quick Bench",
            "Balanced benchmark for comparing routine prompt/output behavior across models or settings.",
            "Throughput, latency, energy, cost, and repeated-run stability.",
            "Requires the selected /v1 model and the context/keep-alive settings shown below.",
            "Appears in Benchmark Results and can be compared against any compatible completed run.",
            "Different model, runtime, or settings snapshots make strict comparisons invalid.",
            "Run"));
        BenchmarkPanels.Add(new BenchmarkPanelItem(
            "ollama-long",
            "Long generation",
            "ForgeCore Quick Bench",
            "Heavier local generation test for sustained decode behavior and energy attribution.",
            "Longer-output tokens/sec, total duration, power draw, energy, and estimated cost.",
            "Requires enough VRAM/RAM for the selected model and context size.",
            "Useful for before/after configuration changes and multi-run summaries.",
            "Large models may fail or throttle on smaller machines; those failures should show as failed rows.",
            "Run"));

        foreach (var profile in ForgeCoreProfiles)
        {
            BenchmarkPanels.Add(new BenchmarkPanelItem(
                $"forgecore-{profile}",
                $"ForgeCore {profile}",
                "ForgeCore Bench",
                DescribeForgeCoreProfile(profile),
                DescribeForgeCoreMeasurements(profile),
                DescribeForgeCoreRequirements(profile),
                "Writes standalone run.json and report.html artifacts. The latest run is loaded into the ForgeCore result list.",
                "Missing optional external tools are setup states. Failed required tests appear as failed lanes with messages.",
                "Run Profile"));
        }
        SelectBenchmarkPanel(BenchmarkPanels[0]);
    }

    public void SelectBenchmarkPanel(BenchmarkPanelItem panel)
    {
        foreach (var item in BenchmarkPanels)
        {
            item.IsActive = ReferenceEquals(item, panel);
            item.IsExpanded = ReferenceEquals(item, panel);
        }

        SelectedBenchmarkPanel = panel;

        if (panel.Id.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase))
        {
            var definition = Definitions.FirstOrDefault(d => string.Equals(d.Name, panel.Title, StringComparison.OrdinalIgnoreCase))
                             ?? Definitions.FirstOrDefault(d => d.Id.Contains(panel.Id.Replace("ollama-", ""), StringComparison.OrdinalIgnoreCase));
            if (definition != null)
            {
                SelectedDefinition = definition;
            }

            ActivateOllamaLane();
            StatusText = $"Selected {panel.Title}. Configure model, runs, context, keep-alive, and power rate below, then press Run.";
            return;
        }

        if (panel.Id.StartsWith("forgecore-", StringComparison.OrdinalIgnoreCase))
        {
            SelectedForgeCoreProfile = panel.Id["forgecore-".Length..];
            ActivateForgeCoreLane();
            ForgeCoreStatusText = $"Selected ForgeCore profile '{SelectedForgeCoreProfile}'. Press Run Profile to execute it or Doctor to check dependencies.";
        }
    }

    public async Task RunBenchmarkPanelAsync(BenchmarkPanelItem panel)
    {
        SelectBenchmarkPanel(panel);
        if (panel.Id.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase))
        {
            await RunBenchmarkAsync();
            return;
        }

        await RunForgeCoreBenchmarkAsync();
    }

    partial void OnBaselineRunChanged(BenchmarkRunResult? value)
    {
        RefreshComparisonView();
    }

    partial void OnComparisonRunChanged(BenchmarkRunResult? value)
    {
        RefreshComparisonView();
    }

    partial void OnSelectedComparisonMetricChanged(string value)
    {
        RefreshComparisonView();
    }

    partial void OnSelectedDataViewChanged(string value)
    {
        RefreshComparisonView();
    }

    partial void OnSelectedDefinitionChanged(BenchmarkDefinition? value)
    {
        UpdateSelectedDefinitionDetail();
    }

    partial void OnSelectedForgeCoreProfileChanged(string value)
    {
        ForgeCoreProfileDetail = DescribeForgeCoreProfile(value);
    }

    private void UpdateSelectedDefinitionDetail()
    {
        SelectedDefinitionDetail = SelectedDefinition == null
            ? "Select a benchmark definition to see what it measures."
            : $"{SelectedDefinition.Name}: {SelectedDefinition.Description} It records tokens/sec, TTFT, total latency, energy, and estimated cost.";
    }

    private void ActivateOllamaLane()
    {
        OllamaPanelBorderBrush = new SolidColorBrush(Color.Parse("#6E8BFF"));
        OllamaPanelBorderThickness = new Thickness(3);
        ForgeCorePanelBorderBrush = new SolidColorBrush(Color.Parse("#232A36"));
        ForgeCorePanelBorderThickness = new Thickness(1);
        ResultsPanelBorderBrush = new SolidColorBrush(Color.Parse("#6E8BFF"));
        ResultsPanelBorderThickness = new Thickness(2.5);
        ActiveLaneText = "Active lane: ForgeCore Quick Bench. The selected model will be tested through ForgeCore Server /v1 and the app-stored result will appear in Benchmark Results.";
    }

    private void ActivateForgeCoreLane()
    {
        OllamaPanelBorderBrush = new SolidColorBrush(Color.Parse("#232A36"));
        OllamaPanelBorderThickness = new Thickness(1);
        ForgeCorePanelBorderBrush = new SolidColorBrush(Color.Parse("#00FF66"));
        ForgeCorePanelBorderThickness = new Thickness(3);
        ResultsPanelBorderBrush = new SolidColorBrush(Color.Parse("#00FF66"));
        ResultsPanelBorderThickness = new Thickness(2.5);
        ActiveLaneText = "Active lane: ForgeCore Bench. The installed benchmark package will run, stream output, and load individual test results from run.json.";
    }

    private static string DescribeForgeCoreProfile(string profile)
    {
        return profile switch
        {
            "smoke" => "Fast CPU and RAM health check. This is the safest first run because it avoids external services and optional third-party tools.",
            "hardware" => "Native CPU/RAM tests plus enabled Phoronix CPU/RAM adapters. Missing optional tools are reported as setup requirements.",
            "graphics" => "Graphics and compute lane for Blender rendering plus ASKAP/Phoronix when those external tools are configured.",
            "llm-smoke" => "Small OpenAI-compatible API validation profile. Use it to confirm endpoint, model, streaming, and basic token metrics.",
            "llm-serving" => "Concurrency and throughput sweep for LLM serving. Captures TTFT, TPOT, latency percentiles, and output tokens/sec.",
            "llm-context" => "Long-context and repeated-prefix behavior checks. Repeated-prefix results remain a timing proxy unless server telemetry proves cache hits.",
            "llm-reliability" => "Tool-call and deterministic task-quality checks. Useful for catching fast-but-wrong regressions.",
            "diffusion" => "OllamaDiffuser image generation performance. Requires a reachable OllamaDiffuser API before it can run.",
            "soak" => "Sustained stability qualification. Runs longer CPU/RAM work and checks integrity plus GPU telemetry.",
            "full" => "Runs every enabled ForgeCore Bench lane. Optional tools that are missing should show as setup needs instead of blocking unrelated lanes.",
            _ => "Select a ForgeCore Bench profile to see what it measures."
        };
    }

    private static string DescribeForgeCoreMeasurements(string profile)
    {
        return profile switch
        {
            "smoke" => "CPU SHA-256 throughput, RAM copy bandwidth, integrity checks, status, score, and artifact paths.",
            "hardware" => "Native CPU/RAM metrics plus any enabled external CPU/RAM benchmark adapters.",
            "graphics" => "Render/compute duration plus GPU telemetry when Blender, ASKAP, or Phoronix are configured.",
            "llm-smoke" => "Basic endpoint success, TTFT, TPOT, latency, token counts, and error reporting.",
            "llm-serving" => "Concurrency scaling, success rate, latency distribution, TTFT, TPOT, and output token throughput.",
            "llm-context" => "Prompt-length scaling, long-context latency, and repeated-prefix timing behavior.",
            "llm-reliability" => "Tool-call validity, required fields, JSON shape, and deterministic task-quality checks.",
            "diffusion" => "Image generation latency, warm/cold behavior, throughput, VRAM, and thermal telemetry.",
            "soak" => "Sustained CPU/RAM work, integrity errors, duration, and GPU temperature limits.",
            "full" => "All enabled ForgeCore Bench lanes, overall score, lane statuses, and generated report paths.",
            _ => "Status, score, metrics, messages, generated run.json, and generated report.html."
        };
    }

    private static string DescribeForgeCoreRequirements(string profile)
    {
        return profile switch
        {
            "smoke" => "Requires only the ForgeCore Bench Python install. NVIDIA telemetry is optional but helpful.",
            "hardware" => "Requires ForgeCore Bench. External Phoronix profiles are optional and reported as setup needs if missing.",
            "graphics" => "Requires configured external Blender or Phoronix/ASKAP tooling for full coverage.",
            "llm-smoke" or "llm-serving" or "llm-context" or "llm-reliability" => "Requires an OpenAI-compatible endpoint, model name, timeout settings, and API key through environment variables when needed.",
            "diffusion" => "Requires a running OllamaDiffuser-compatible API endpoint.",
            "soak" => "Requires enough time and thermal headroom for a sustained stability run.",
            "full" => "Requires all desired optional tools and endpoints. Missing optional tools should not block unrelated lanes.",
            _ => "Requires ForgeCore Bench and any optional tools used by the selected profile."
        };
    }

    private void UpdateForgeCoreReadiness()
    {
        var python = GetForgeCorePythonPath();
        ForgeCorePythonPath = python;
        if (File.Exists(python))
        {
            ForgeCoreStatusText = $"ForgeCore Bench installed: {python}";
            ForgeCoreSetupGuideText = $"Install found. Home: {GetForgeCoreBenchRoot()}  Python: {python}  Override with FORGECORE_BENCH_HOME or FORGECORE_BENCH_PYTHON.";
            return;
        }

        ForgeCoreStatusText = "ForgeCore Bench install not found. Expected the handoff venv beside the app workspace.";
        ForgeCoreSetupGuideText = "Install not found. Place the forgecore-bench handoff folder beside the app workspace, set FORGECORE_BENCH_HOME to the extracted package folder, or set FORGECORE_BENCH_PYTHON to a venv python that has forgecore-bench installed.";
    }

    private async Task ReloadResultsAsync()
    {
        var results = await _benchmarkService.GetRecentRunsAsync(50);
        Results.Clear();
        ComparableRuns.Clear();
        foreach (var result in results)
        {
            Results.Add(result);
            if (result.IsCompleted)
            {
                ComparableRuns.Add(result);
            }
        }
        SelectedResult = Results.FirstOrDefault();
        BaselineRun ??= ComparableRuns.Skip(1).FirstOrDefault();
        ComparisonRun ??= ComparableRuns.FirstOrDefault();
        UpdateTotals();
        RefreshComparisonView();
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

        if (value.IsCompleted)
        {
            ComparisonRun = value;
            BaselineRun ??= ComparableRuns.FirstOrDefault(r => r.Id != value.Id);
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
        ActivateOllamaLane();
        if (SelectedDefinition == null)
        {
            StatusText = "Select a benchmark definition first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(SelectedModel))
        {
            StatusText = "No model available. Is ForgeCore Server running and is its active runtime healthy?";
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
                if (run.IsCompleted)
                {
                    ComparableRuns.Insert(0, run);
                }
            }
            SelectedResult = runs.LastOrDefault();
            ComparisonRun = runs.LastOrDefault(r => r.IsCompleted) ?? ComparisonRun;
            BaselineRun ??= ComparableRuns.Skip(1).FirstOrDefault();
            StatusText = $"Completed {runs.Count} run(s). {SelectedDefinition.Name} @ {SelectedModel}";
            UpdateTotals();
            RefreshComparisonView();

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
        ForgeCoreStatusText = "Refreshed ForgeCore Bench readiness and saved results.";
    }

    [RelayCommand]
    private void CompareSelected()
    {
        RefreshComparisonView();
    }

    private void RefreshComparisonView()
    {
        if (BaselineRun == null || ComparisonRun == null)
        {
            ComparisonText = "Select any two completed runs to compare. Use the metric and view selectors to change what data is shown.";
            return;
        }

        var comparison = _comparisonService.Compare(BaselineRun, ComparisonRun);
        if (!comparison.IsValid)
        {
            ComparisonText =
                $"INVALID COMPARISON\n" +
                $"Baseline: {DescribeRun(BaselineRun)}\n" +
                $"Comparison: {DescribeRun(ComparisonRun)}\n\n" +
                string.Join("\n", comparison.InvalidationReasons);
            return;
        }

        ComparisonText = SelectedDataView switch
        {
            "Delta view" => BuildDeltaComparisonText(BaselineRun, ComparisonRun, comparison),
            "Series summary" => BuildSeriesComparisonText(),
            "Trend table" => BuildTrendTableText(),
            "Run details" => BuildRunDetailsComparisonText(BaselineRun, ComparisonRun),
            _ => BuildSideBySideComparisonText(BaselineRun, ComparisonRun, comparison)
        };
    }

    private string BuildSideBySideComparisonText(BenchmarkRunResult baseline, BenchmarkRunResult target, BenchmarkComparison comparison)
    {
        var metric = SelectedComparisonMetric;
        var lines = new List<string>
        {
            $"METRIC VIEW: {metric}",
            $"Baseline:   {DescribeRun(baseline)}",
            $"Comparison: {DescribeRun(target)}",
            ""
        };

        if (metric is "Full decision" or "Speed")
        {
            lines.Add($"Speed:   {baseline.TokensPerSecond:0.00} -> {target.TokensPerSecond:0.00} tok/s  ({comparison.TokensPerSecondDelta:+0.00;-0.00}, {comparison.TokensPerSecondPercent:+0.0;-0.0}%)  {comparison.SpeedVerdict}");
        }
        if (metric is "Full decision" or "Latency")
        {
            lines.Add($"TTFT:    {baseline.TimeToFirstTokenMs:0} -> {target.TimeToFirstTokenMs:0} ms  ({comparison.TimeToFirstTokenDeltaMs:+0.0;-0.0} ms)");
            lines.Add($"Total:   {baseline.TotalDurationMs:0} -> {target.TotalDurationMs:0} ms");
        }
        if (metric is "Full decision" or "Energy")
        {
            lines.Add($"Energy:  {baseline.EnergyWattHours:0.0000} -> {target.EnergyWattHours:0.0000} Wh  ({comparison.EnergyDeltaWh:+0.0000;-0.0000})  {comparison.EnergyVerdict}");
        }
        if (metric is "Full decision" or "Cost")
        {
            lines.Add($"Cost:    {baseline.EstimatedCostUsd:0.000000} -> {target.EstimatedCostUsd:0.000000} USD  ({comparison.CostDeltaUsd:+0.000000;-0.000000})");
        }
        if (metric is "Full decision" or "Reliability")
        {
            lines.Add($"Status:  {baseline.Status} -> {target.Status}");
            lines.Add($"Power:   {baseline.PowerSource} -> {target.PowerSource}");
        }
        if (metric == "Raw details")
        {
            lines.Add(BuildRunDetailsComparisonText(baseline, target));
        }

        lines.Add("");
        lines.Add($"OVERALL: {comparison.OverallVerdict}");
        return string.Join("\n", lines);
    }

    private string BuildDeltaComparisonText(BenchmarkRunResult baseline, BenchmarkRunResult target, BenchmarkComparison comparison)
    {
        return
            $"DELTA VIEW  {DescribeRun(target)} vs {DescribeRun(baseline)}\n\n" +
            $"tokens/sec delta: {comparison.TokensPerSecondDelta:+0.00;-0.00} ({comparison.TokensPerSecondPercent:+0.0;-0.0}%)\n" +
            $"TTFT delta:       {comparison.TimeToFirstTokenDeltaMs:+0.0;-0.0} ms\n" +
            $"energy delta:     {comparison.EnergyDeltaWh:+0.0000;-0.0000} Wh\n" +
            $"cost delta:       {comparison.CostDeltaUsd:+0.000000;-0.000000} USD\n\n" +
            $"speed: {comparison.SpeedVerdict}   energy: {comparison.EnergyVerdict}   overall: {comparison.OverallVerdict}";
    }

    private string BuildSeriesComparisonText()
    {
        var anchor = ComparisonRun ?? BaselineRun;
        if (anchor == null)
        {
            return "No completed run selected.";
        }

        var group = ComparableRuns
            .Where(r => r.DefinitionId == anchor.DefinitionId && r.Model == anchor.Model)
            .ToList();
        var summary = _benchmarkService.Summarize(group);
        return
            $"SERIES SUMMARY  {summary.DefinitionName} @ {summary.Model}\n" +
            $"completed: {summary.CompletedCount}/{summary.RunCount}\n" +
            $"tok/s avg {summary.AvgTokensPerSecond}  median {summary.MedianTokensPerSecond}  min {summary.MinTokensPerSecond}  max {summary.MaxTokensPerSecond}  stddev {summary.StdDevTokensPerSecond}\n" +
            $"TTFT avg {summary.AvgTimeToFirstTokenMs} ms   total avg {summary.AvgTotalDurationMs} ms\n" +
            $"power avg {summary.AvgPowerWatts} W   energy total {summary.TotalAttributedEnergyWh} Wh   cost total {summary.TotalCostUsd:0.000000} USD";
    }

    private string BuildTrendTableText()
    {
        var rows = ComparableRuns.Take(12).Select(r =>
            $"{r.StartedAt:MM-dd HH:mm}  {r.DefinitionName,-17} {TrimForTable(r.Model),-18} {r.TokensPerSecond,8:0.00} tok/s  {r.TimeToFirstTokenMs,6:0} ms  {r.EnergyWattHours,8:0.0000} Wh  {r.EstimatedCostUsd,9:0.000000} USD");
        return "TREND TABLE\nDate/time     Definition        Model                 Speed     TTFT       Energy       Cost\n" + string.Join("\n", rows);
    }

    private static string BuildRunDetailsComparisonText(BenchmarkRunResult baseline, BenchmarkRunResult target)
    {
        return
            $"BASELINE DETAILS\n{DescribeRun(baseline)}\n" +
            $"prompt tokens: {baseline.PromptTokens}   generated: {baseline.GeneratedTokens}\n" +
            $"avg power: {baseline.AvgPowerWatts:0.0} W   peak: {baseline.PeakPowerWatts:0.0} W   source: {baseline.PowerSource}\n\n" +
            $"COMPARISON DETAILS\n{DescribeRun(target)}\n" +
            $"prompt tokens: {target.PromptTokens}   generated: {target.GeneratedTokens}\n" +
            $"avg power: {target.AvgPowerWatts:0.0} W   peak: {target.PeakPowerWatts:0.0} W   source: {target.PowerSource}";
    }

    private static string DescribeRun(BenchmarkRunResult run)
    {
        return $"{run.DefinitionName} @ {run.Model} [{run.StartedAt:MM-dd HH:mm:ss}]";
    }

    private static string TrimForTable(string value)
    {
        return value.Length <= 18 ? value : value[..15] + "...";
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
                AppVersion.ArtifactName("benchmarks-export", "csv"));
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
                AppVersion.ArtifactName("benchmarks-bundle", "json"));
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

    [RelayCommand]
    private async Task RunForgeCoreDoctorAsync()
    {
        ActivateForgeCoreLane();
        if (IsForgeCoreRunning)
        {
            return;
        }

        IsForgeCoreRunning = true;
        ForgeCoreOutput = "";
        ForgeCoreStatusText = "Running ForgeCore Bench doctor...";

        try
        {
            var result = await RunForgeCoreBenchProcessAsync(new[] { "doctor" }, _cts.Token);
            ForgeCoreStatusText = result.ExitCode == 0
                ? "ForgeCore Bench doctor completed."
                : $"ForgeCore Bench doctor exited with code {result.ExitCode}.";
        }
        catch (Exception ex)
        {
            ForgeCoreStatusText = $"ForgeCore Bench doctor failed: {ex.Message}";
        }
        finally
        {
            IsForgeCoreRunning = false;
        }
    }

    [RelayCommand]
    private async Task CalibrateForgeCoreSamplingAsync()
    {
        ActivateForgeCoreLane();
        if (IsForgeCoreRunning)
        {
            return;
        }

        IsForgeCoreRunning = true;
        ForgeCoreOutput = "";
        ForgeCoreStatusText = "Calibrating ForgeCore telemetry sampling...";

        try
        {
            var result = await RunForgeCoreBenchProcessAsync(new[] { "calibrate-sampling", "--duration", "3" }, _cts.Token);
            ForgeCoreStatusText = result.ExitCode == 0
                ? "Telemetry sampling calibration completed. Use the finest recommended rate for short before/after GPU logs."
                : $"Telemetry sampling calibration exited with code {result.ExitCode}.";
        }
        catch (Exception ex)
        {
            ForgeCoreStatusText = $"Telemetry sampling calibration failed: {ex.Message}";
        }
        finally
        {
            IsForgeCoreRunning = false;
        }
    }

    [RelayCommand]
    private async Task RunForgeCoreBenchmarkAsync()
    {
        ActivateForgeCoreLane();
        if (IsForgeCoreRunning)
        {
            return;
        }

        IsForgeCoreRunning = true;
        ForgeCoreOutput = "";
        ForgeCoreResults.Clear();
        LastForgeCoreReportPath = "";
        LastForgeCoreRunJsonPath = "";
        ForgeCoreSummaryText = $"Running ForgeCore Bench '{SelectedForgeCoreProfile}'...";
        ForgeCoreStatusText = $"Running ForgeCore Bench profile '{SelectedForgeCoreProfile}'...";

        try
        {
            var result = await RunForgeCoreBenchProcessAsync(BuildForgeCoreRunArguments(), _cts.Token);

            if (!TryCaptureForgeCoreReportPath(result.StandardOutput, out var completionMessage))
            {
                ForgeCoreOutput += "ForgeCore Bench did not emit a machine-readable completion object." + Environment.NewLine;
            }

            LoadForgeCoreRunResults();
            ForgeCoreStatusText = result.ExitCode == 0
                ? $"ForgeCore Bench '{SelectedForgeCoreProfile}' completed. {completionMessage} Report: {LastForgeCoreReportPath}"
                : $"ForgeCore Bench '{SelectedForgeCoreProfile}' exited with code {result.ExitCode}. {completionMessage}";
        }
        catch (Exception ex)
        {
            ForgeCoreStatusText = $"ForgeCore Bench run failed: {ex.Message}";
            ForgeCoreSummaryText = ForgeCoreStatusText;
        }
        finally
        {
            IsForgeCoreRunning = false;
        }
    }

    [RelayCommand]
    private void OpenForgeCoreReport()
    {
        if (!EnsureForgeCoreReportLoaded())
        {
            ForgeCoreStatusText = "No ForgeCore Bench report is available yet.";
            return;
        }

        ForgeCoreStatusText = "ForgeCore Bench report is loaded in the app. Use View Report to inspect or export it.";
    }

    public bool EnsureForgeCoreReportLoaded()
    {
        if (string.IsNullOrWhiteSpace(LastForgeCoreRunJsonPath) || !File.Exists(LastForgeCoreRunJsonPath))
        {
            LastForgeCoreRunJsonPath = FindLatestForgeCoreRunJsonPath();
        }

        if (string.IsNullOrWhiteSpace(LastForgeCoreRunJsonPath) || !File.Exists(LastForgeCoreRunJsonPath))
        {
            ForgeCoreSummaryText = "No ForgeCore Bench run.json is available yet.";
            return false;
        }

        LastForgeCoreReportPath = Path.Combine(Path.GetDirectoryName(LastForgeCoreRunJsonPath) ?? "", "report.html");
        LoadForgeCoreRunResults();
        return true;
    }

    private string[] BuildForgeCoreRunArguments()
    {
        var args = new List<string>
        {
            "run",
            "--profile",
            SelectedForgeCoreProfile,
            "--output-dir",
            string.IsNullOrWhiteSpace(ForgeCoreOutputDirectory) ? ".\\verification-runs" : ForgeCoreOutputDirectory.Trim(),
            "--json"
        };

        if (!string.IsNullOrWhiteSpace(ForgeCoreEndpoint))
        {
            args.Add("--endpoint");
            args.Add(ForgeCoreEndpoint.Trim());
        }

        if (!string.IsNullOrWhiteSpace(ForgeCoreModel))
        {
            args.Add("--model");
            args.Add(ForgeCoreModel.Trim());
        }

        return args.ToArray();
    }

    public string BuildForgeCoreReportText()
    {
        EnsureForgeCoreReportLoaded();
        var lines = new List<string>
        {
            "FORGECORE BENCH REPORT",
            "",
            ForgeCoreSummaryText,
            "",
            $"run.json:    {LastForgeCoreRunJsonPath}",
            $"report.html: {LastForgeCoreReportPath}",
            "",
            "RESULTS"
        };

        if (ForgeCoreResults.Count == 0)
        {
            lines.Add("No ForgeCore result rows are loaded.");
        }
        else
        {
            foreach (var row in ForgeCoreResults)
            {
                lines.Add("");
                lines.Add($"{row.Name} [{row.Status}] {row.Duration}");
                lines.Add($"metrics: {row.Metrics}");
                if (!string.IsNullOrWhiteSpace(row.Message))
                {
                    lines.Add($"message: {row.Message}");
                }
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    public async Task ExportForgeCoreReportCsvAsync(string filePath)
    {
        EnsureForgeCoreReportLoaded();
        var lines = new List<string>
        {
            "name,status,duration,metrics,message,run_json,report_html"
        };

        foreach (var row in ForgeCoreResults)
        {
            lines.Add(string.Join(",",
                Csv(row.Name),
                Csv(row.Status),
                Csv(row.Duration),
                Csv(row.Metrics),
                Csv(row.Message),
                Csv(LastForgeCoreRunJsonPath),
                Csv(LastForgeCoreReportPath)));
        }

        await File.WriteAllTextAsync(filePath, string.Join(Environment.NewLine, lines), Encoding.UTF8);
    }

    public async Task ExportForgeCoreReportPdfAsync(string filePath)
    {
        EnsureForgeCoreReportLoaded();
        var text = BuildForgeCoreReportText();
        await File.WriteAllBytesAsync(filePath, BuildSimplePdf("ForgeCore Bench Report", text));
    }

    private static string Csv(string value)
    {
        value ??= "";
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static byte[] BuildSimplePdf(string title, string text)
    {
        var wrappedLines = WrapPdfLines(text, 96)
            .ToList();

        var pages = wrappedLines
            .Select((line, index) => (line, index))
            .GroupBy(item => item.index / 58)
            .Select(group => group.Select(item => item.line).ToList())
            .ToList();
        if (pages.Count == 0)
        {
            pages.Add(new List<string> { "" });
        }

        var pageObjectIds = Enumerable.Range(0, pages.Count)
            .Select(index => 4 + (index * 2))
            .ToList();
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", pageObjectIds.Select(id => $"{id} 0 R"))}] /Count {pages.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"
        };

        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            var pageObjectId = pageObjectIds[pageIndex];
            var contentObjectId = pageObjectId + 1;
            var content = BuildPdfPageContent(title, pages[pageIndex], pageIndex + 1, pages.Count);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentObjectId} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream");
        }

        var pdf = new StringBuilder();
        var offsets = new List<int>();
        pdf.AppendLine("%PDF-1.4");
        foreach (var obj in objects.Select((value, index) => (value, index)))
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.AppendLine($"{obj.index + 1} 0 obj");
            pdf.AppendLine(obj.value);
            pdf.AppendLine("endobj");
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.AppendLine("xref");
        pdf.AppendLine($"0 {objects.Count + 1}");
        pdf.AppendLine("0000000000 65535 f ");
        foreach (var offset in offsets)
        {
            pdf.AppendLine($"{offset:0000000000} 00000 n ");
        }

        pdf.AppendLine("trailer");
        pdf.AppendLine($"<< /Size {objects.Count + 1} /Root 1 0 R >>");
        pdf.AppendLine("startxref");
        pdf.AppendLine(xrefOffset.ToString());
        pdf.AppendLine("%%EOF");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string BuildPdfPageContent(string title, IReadOnlyList<string> lines, int pageNumber, int pageCount)
    {
        var content = new StringBuilder();
        content.AppendLine("BT");
        content.AppendLine("/F1 10 Tf");
        content.AppendLine("46 792 Td");
        content.AppendLine($"({EscapePdfText(title)} page {pageNumber}/{pageCount}) Tj");
        content.AppendLine("0 -18 Td");
        foreach (var line in lines)
        {
            content.AppendLine($"({EscapePdfText(line)}) Tj");
            content.AppendLine("0 -12 Td");
        }
        content.AppendLine("ET");
        return content.ToString();
    }

    private static IEnumerable<string> WrapPdfLines(string text, int maxLength)
    {
        foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine;
            if (line.Length == 0)
            {
                yield return "";
                continue;
            }

            while (line.Length > maxLength)
            {
                yield return line[..maxLength];
                line = line[maxLength..];
            }

            yield return line;
        }
    }

    private static string EscapePdfText(string value)
    {
        return value
            .Replace("\\", "\\\\")
            .Replace("(", "\\(")
            .Replace(")", "\\)")
            .Replace("σ", "sigma");
    }

    private static string FindLatestForgeCoreReportPath()
    {
        var root = GetForgeCoreBenchRoot();
        if (string.IsNullOrWhiteSpace(root))
        {
            return "";
        }

        var runsDir = Path.Combine(root, "verification-runs");
        if (!Directory.Exists(runsDir))
        {
            return "";
        }

        return Directory.EnumerateFiles(runsDir, "report.html", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault()
            ?.FullName ?? "";
    }

    private void LoadLatestForgeCoreRunIfAvailable()
    {
        LastForgeCoreRunJsonPath = FindLatestForgeCoreRunJsonPath();
        if (string.IsNullOrWhiteSpace(LastForgeCoreRunJsonPath))
        {
            return;
        }

        LastForgeCoreReportPath = Path.Combine(Path.GetDirectoryName(LastForgeCoreRunJsonPath) ?? "", "report.html");
        try
        {
            LoadForgeCoreRunResults();
        }
        catch (Exception ex)
        {
            ForgeCoreSummaryText = $"Latest ForgeCore run could not be loaded: {ex.Message}";
        }
    }

    private static string FindLatestForgeCoreRunJsonPath()
    {
        var root = GetForgeCoreBenchRoot();
        if (string.IsNullOrWhiteSpace(root))
        {
            return "";
        }

        var runsDir = Path.Combine(root, "verification-runs");
        if (!Directory.Exists(runsDir))
        {
            return "";
        }

        return Directory.EnumerateFiles(runsDir, "run.json", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault()
            ?.FullName ?? "";
    }

    private async Task<ForgeCoreProcessResult> RunForgeCoreBenchProcessAsync(string[] args, CancellationToken cancellationToken)
    {
        var python = GetForgeCorePythonPath();
        var root = GetForgeCoreBenchRoot();
        if (!File.Exists(python) || string.IsNullOrWhiteSpace(root))
        {
            throw new FileNotFoundException("Could not find the ForgeCore Bench virtual environment.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = python,
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-m");
        startInfo.ArgumentList.Add("forgecore_bench");
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var output = new StringBuilder();
        var error = new StringBuilder();

        process.OutputDataReceived += (_, e) => AppendForgeCoreLine(e.Data, output);
        process.ErrorDataReceived += (_, e) => AppendForgeCoreLine(e.Data, error);

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync(cancellationToken);

        return new ForgeCoreProcessResult(process.ExitCode, output.ToString(), error.ToString());
    }

    private void AppendForgeCoreLine(string? line, StringBuilder sink)
    {
        if (line == null)
        {
            return;
        }

        lock (sink)
        {
            sink.AppendLine(line);
        }

        Dispatcher.UIThread.Post(() =>
        {
            ForgeCoreOutput += line + Environment.NewLine;
        });
    }

    private bool TryCaptureForgeCoreReportPath(string standardOutput, out string completionMessage)
    {
        completionMessage = "";
        foreach (var line in standardOutput.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            if (line.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (doc.RootElement.TryGetProperty("run_json", out var runJson))
                    {
                        LastForgeCoreRunJsonPath = runJson.GetString() ?? "";
                    }
                    if (doc.RootElement.TryGetProperty("report_html", out var report))
                    {
                        LastForgeCoreReportPath = report.GetString() ?? "";
                    }

                    var status = doc.RootElement.TryGetProperty("status", out var statusElement)
                        ? statusElement.GetString() ?? "unknown"
                        : "unknown";
                    var score = doc.RootElement.TryGetProperty("score", out var scoreElement) && scoreElement.TryGetDouble(out var parsedScore)
                        ? parsedScore.ToString("0.0")
                        : "n/a";
                    completionMessage = $"Completion JSON received: status {status.ToUpperInvariant()}, score {score}.";
                    return true;
                }
                catch (JsonException ex)
                {
                    completionMessage = $"Completion JSON parse failed: {ex.Message}";
                    return false;
                }
            }
        }

        return false;
    }

    private void LoadForgeCoreRunResults()
    {
        if (string.IsNullOrWhiteSpace(LastForgeCoreRunJsonPath) || !File.Exists(LastForgeCoreRunJsonPath))
        {
            ForgeCoreSummaryText = "ForgeCore Bench completed but no run.json path was captured.";
            return;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(LastForgeCoreRunJsonPath));
        var root = doc.RootElement;
        var status = root.TryGetProperty("status", out var statusElement) ? statusElement.GetString() ?? "unknown" : "unknown";
        var score = root.TryGetProperty("score", out var scoreElement) ? scoreElement.GetDouble() : 0.0;
        var profile = root.TryGetProperty("profile", out var profileElement) ? profileElement.GetString() ?? SelectedForgeCoreProfile : SelectedForgeCoreProfile;

        ForgeCoreResults.Clear();
        if (root.TryGetProperty("results", out var resultsElement) && resultsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var result in resultsElement.EnumerateArray())
            {
                var name = result.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? "" : "";
                var testStatus = result.TryGetProperty("status", out var testStatusElement) ? testStatusElement.GetString() ?? "" : "";
                var message = result.TryGetProperty("message", out var messageElement) ? messageElement.GetString() ?? "" : "";
                var duration = result.TryGetProperty("duration_seconds", out var durationElement) ? durationElement.GetDouble() : 0.0;
                ForgeCoreResults.Add(new ForgeCoreBenchResultRow(
                    name,
                    testStatus.ToUpperInvariant(),
                    $"{duration:0.00}s",
                    BuildMetricSummary(result),
                    message));
            }
        }

        ForgeCoreSummaryText = $"Profile {profile}: {status.ToUpperInvariant()} with score {score:0.0}. {ForgeCoreResults.Count} test result(s) loaded.";
    }

    private static string BuildMetricSummary(JsonElement result)
    {
        if (!result.TryGetProperty("metrics", out var metrics) || metrics.ValueKind != JsonValueKind.Object)
        {
            return "No metrics reported.";
        }

        var summaries = metrics.EnumerateObject()
            .Take(4)
            .Select(metric =>
            {
                var value = metric.Value.TryGetProperty("value", out var valueElement)
                    ? FormatMetricValue(valueElement)
                    : "";
                var unit = metric.Value.TryGetProperty("unit", out var unitElement)
                    ? unitElement.GetString() ?? ""
                    : "";
                return $"{metric.Name}: {value} {unit}".Trim();
            });

        return string.Join("  |  ", summaries);
    }

    private static string FormatMetricValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDouble(out var number) => number.ToString("0.##"),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.String => value.GetString() ?? "",
            _ => value.ToString()
        };
    }

    private static string GetForgeCorePythonPath()
    {
        var envPython = Environment.GetEnvironmentVariable("FORGECORE_BENCH_PYTHON");
        if (!string.IsNullOrWhiteSpace(envPython) && File.Exists(envPython))
        {
            return envPython;
        }

        var root = GetForgeCoreBenchRoot();
        if (string.IsNullOrWhiteSpace(root))
        {
            return "";
        }

        var candidates = new[]
        {
            Path.Combine(root, ".venv", "Scripts", "python.exe"),
            Path.Combine(root, ".venv-clean-codex", "Scripts", "python.exe"),
            Path.Combine(root, "venv", "Scripts", "python.exe"),
            Path.Combine(root, ".venv", "bin", "python"),
            Path.Combine(root, "venv", "bin", "python")
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    private static string GetForgeCoreBenchRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("FORGECORE_BENCH_HOME");
        if (!string.IsNullOrWhiteSpace(envRoot) && Directory.Exists(envRoot))
        {
            return envRoot;
        }

        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            var candidates = new[]
            {
                Path.Combine(current.FullName, "tools", "forgecore-bench-0.1.0-llm-handoff"),
                Path.Combine(current.FullName, "forgecore-bench-0.1.0-llm-handoff")
            };

            foreach (var candidate in candidates)
            {
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            current = current.Parent;
        }

        return "";
    }

    private sealed record ForgeCoreProcessResult(int ExitCode, string StandardOutput, string StandardError);

    public sealed record ForgeCoreBenchResultRow(
        string Name,
        string Status,
        string Duration,
        string Metrics,
        string Message);

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}

public partial class BenchmarkPanelItem : ObservableObject
{
    public BenchmarkPanelItem(
        string id,
        string title,
        string lane,
        string summary,
        string measurements,
        string requirements,
        string outputs,
        string failureModes,
        string actionLabel)
    {
        Id = id;
        Title = title;
        Lane = lane;
        Summary = summary;
        Measurements = measurements;
        Requirements = requirements;
        Outputs = outputs;
        FailureModes = failureModes;
        ActionLabel = actionLabel;
        VisualValues = BuildPrimaryVisualValues(id);
        SecondaryVisualValues = BuildSecondaryVisualValues(id);
        VisualLeftLabel = BuildVisualLeftLabel(id);
        VisualRightLabel = BuildVisualRightLabel(id);
        VisualAxisLabel = BuildVisualAxisLabel(id);
        VisualGoalLabel = BuildVisualGoalLabel(id);
        VisualCaption = BuildVisualCaption(id);
        HumanOutcome = BuildHumanOutcome(id);
        HumanSummary = BuildHumanSummary(id);
        ComponentFocus = BuildComponentFocus(id);
    }

    public string Id { get; }
    public string Title { get; }
    public string Lane { get; }
    public string Summary { get; }
    public string Measurements { get; }
    public string Requirements { get; }
    public string Outputs { get; }
    public string FailureModes { get; }
    public string ActionLabel { get; }
    public IReadOnlyList<double> VisualValues { get; }
    public IReadOnlyList<double> SecondaryVisualValues { get; }
    public string VisualLeftLabel { get; }
    public string VisualRightLabel { get; }
    public string VisualAxisLabel { get; }
    public string VisualGoalLabel { get; }
    public string VisualCaption { get; }
    public string HumanOutcome { get; }
    public string HumanSummary { get; }
    public string ComponentFocus { get; }
    public string StateText => IsActive ? "SELECTED" : "CLICK TO SELECT";
    public string DetailToggleText => IsExpanded ? "DETAILS SHOWN" : "DETAILS HIDDEN";
    public string AccentHex => Lane == "ForgeCore Bench" ? "#00FF66" : "#6E8BFF";
    public IBrush AccentBrush => new SolidColorBrush(Color.Parse(AccentHex));
    public IBrush CardBorderBrush => IsActive
        ? new SolidColorBrush(Color.Parse(AccentHex))
        : new SolidColorBrush(Color.Parse("#232A36"));
    public Thickness CardBorderThickness => IsActive ? new Thickness(3) : new Thickness(1);

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isActive;

    partial void OnIsExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(DetailToggleText));
    }

    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(CardBorderThickness));
    }

    private static IReadOnlyList<double> BuildPrimaryVisualValues(string id)
    {
        return id switch
        {
            "ollama-short" => new[] { 0.20, 0.18, 0.19, 0.23, 0.21, 0.20, 0.22, 0.19, 0.18, 0.21, 0.20, 0.19 },
            "ollama-medium" => new[] { 0.28, 0.31, 0.29, 0.34, 0.36, 0.33, 0.38, 0.35, 0.37, 0.34, 0.36, 0.35 },
            "ollama-long" => new[] { 0.44, 0.47, 0.49, 0.52, 0.55, 0.58, 0.61, 0.64, 0.66, 0.69, 0.72, 0.76 },
            "forgecore-smoke" => new[] { 0.18, 0.20, 0.19, 0.24, 0.22, 0.20, 0.23, 0.21, 0.24, 0.22, 0.23, 0.21 },
            "forgecore-hardware" => new[] { 0.25, 0.34, 0.30, 0.44, 0.36, 0.50, 0.39, 0.54, 0.42, 0.58, 0.46, 0.62 },
            "forgecore-graphics" => new[] { 0.33, 0.55, 0.38, 0.68, 0.41, 0.72, 0.46, 0.64, 0.40, 0.76, 0.48, 0.70 },
            "forgecore-llm-smoke" => new[] { 0.22, 0.26, 0.24, 0.28, 0.27, 0.29, 0.25, 0.30, 0.26, 0.29, 0.27, 0.28 },
            "forgecore-llm-serving" => new[] { 0.24, 0.30, 0.38, 0.47, 0.58, 0.66, 0.74, 0.80, 0.84, 0.78, 0.71, 0.65 },
            "forgecore-llm-context" => new[] { 0.18, 0.24, 0.31, 0.39, 0.49, 0.60, 0.70, 0.79, 0.86, 0.90, 0.94, 0.97 },
            "forgecore-llm-reliability" => new[] { 0.18, 0.20, 0.21, 0.19, 0.23, 0.22, 0.20, 0.21, 0.19, 0.22, 0.20, 0.21 },
            "forgecore-diffusion" => new[] { 0.58, 0.42, 0.63, 0.46, 0.68, 0.50, 0.72, 0.55, 0.76, 0.58, 0.70, 0.52 },
            "forgecore-soak" => new[] { 0.28, 0.29, 0.31, 0.33, 0.34, 0.36, 0.37, 0.39, 0.41, 0.43, 0.44, 0.46 },
            "forgecore-full" => new[] { 0.20, 0.34, 0.47, 0.28, 0.63, 0.42, 0.76, 0.55, 0.36, 0.82, 0.50, 0.69 },
            _ => new[] { 0.25, 0.30, 0.28, 0.35, 0.32, 0.38, 0.36, 0.40 }
        };
    }

    private static IReadOnlyList<double> BuildSecondaryVisualValues(string id)
    {
        return id switch
        {
            "ollama-short" => new[] { 0.14, 0.15, 0.14, 0.15, 0.16, 0.15, 0.16, 0.14, 0.15, 0.15 },
            "ollama-medium" => new[] { 0.20, 0.22, 0.23, 0.24, 0.25, 0.25, 0.26, 0.25, 0.27, 0.26 },
            "ollama-long" => new[] { 0.31, 0.33, 0.35, 0.37, 0.39, 0.42, 0.44, 0.47, 0.49, 0.52 },
            "forgecore-smoke" => new[] { 0.12, 0.14, 0.13, 0.15, 0.14, 0.16, 0.14, 0.15 },
            "forgecore-hardware" => new[] { 0.18, 0.24, 0.21, 0.29, 0.26, 0.33, 0.30, 0.36, 0.32 },
            "forgecore-graphics" => new[] { 0.22, 0.49, 0.25, 0.55, 0.28, 0.60, 0.31, 0.52, 0.29 },
            "forgecore-llm-smoke" => new[] { 0.16, 0.19, 0.18, 0.20, 0.19, 0.21, 0.18, 0.20 },
            "forgecore-llm-serving" => new[] { 0.18, 0.25, 0.33, 0.42, 0.51, 0.58, 0.63, 0.60, 0.55 },
            "forgecore-llm-context" => new[] { 0.12, 0.16, 0.22, 0.30, 0.41, 0.53, 0.65, 0.77, 0.86 },
            "forgecore-llm-reliability" => new[] { 0.72, 0.74, 0.73, 0.76, 0.75, 0.78, 0.77, 0.79 },
            "forgecore-diffusion" => new[] { 0.48, 0.34, 0.54, 0.38, 0.60, 0.42, 0.66, 0.45, 0.61 },
            "forgecore-soak" => new[] { 0.16, 0.17, 0.17, 0.18, 0.18, 0.19, 0.20, 0.20, 0.21 },
            "forgecore-full" => new[] { 0.12, 0.22, 0.35, 0.18, 0.50, 0.32, 0.61, 0.45, 0.26, 0.68 },
            _ => Array.Empty<double>()
        };
    }

    private static string BuildVisualLeftLabel(string id)
    {
        return id.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase) ? "first token" : "setup";
    }

    private static string BuildVisualRightLabel(string id)
    {
        return id switch
        {
            "forgecore-soak" => "thermal drift",
            "forgecore-full" => "suite span",
            "forgecore-llm-serving" => "load",
            "forgecore-llm-context" => "long context",
            _ when id.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase) => "decode",
            _ => "steady"
        };
    }

    private static string BuildVisualAxisLabel(string id)
    {
        return id switch
        {
            "forgecore-llm-reliability" => "validity",
            "forgecore-hardware" => "bandwidth",
            "forgecore-graphics" or "forgecore-diffusion" => "render time",
            _ => "latency"
        };
    }

    private static string BuildVisualGoalLabel(string id)
    {
        return id switch
        {
            "forgecore-llm-reliability" => "pass band",
            "forgecore-soak" => "stable band",
            "forgecore-full" => "lane gates",
            _ => "target"
        };
    }

    private static string BuildVisualCaption(string id)
    {
        return id switch
        {
            "ollama-short" => "Dots show quick prompt phases; tighter left-side clusters mean fast startup.",
            "ollama-medium" => "Dots spread across a balanced prompt; the second trace suggests power use.",
            "ollama-long" => "Dots drift right as sustained generation stresses memory, power, and thermals.",
            "forgecore-smoke" => "CPU and RAM checks should cluster tightly with quick pass/fail feedback.",
            "forgecore-hardware" => "Alternating dots represent CPU and memory bandwidth sweeps.",
            "forgecore-graphics" => "Render samples expose shader, GPU, and external-tool latency spikes.",
            "forgecore-llm-smoke" => "Endpoint checks stay compact when streaming and model auth are healthy.",
            "forgecore-llm-serving" => "Concurrent load pushes dots right as throughput and latency scale.",
            "forgecore-llm-context" => "Longer prompts move right as context length increases prefill cost.",
            "forgecore-llm-reliability" => "Validity dots should stay inside the pass band with low timing noise.",
            "forgecore-diffusion" => "Image generations alternate cold/warm render timings and VRAM pressure.",
            "forgecore-soak" => "A slow rightward creep signals sustained thermal or memory drift.",
            "forgecore-full" => "Each dot family represents one benchmark lane in the full suite.",
            _ => "Dots show sampled benchmark phases across the selected tool."
        };
    }

    private static string BuildHumanOutcome(string id)
    {
        return id switch
        {
            "ollama-short" => "Faster first answer",
            "ollama-medium" => "Better everyday model speed",
            "ollama-long" => "Sustained generation strength",
            "forgecore-smoke" => "Quick machine health",
            "forgecore-hardware" => "Faster CPU and RAM",
            "forgecore-graphics" => "More graphics/rendering power",
            "forgecore-llm-smoke" => "Endpoint actually works",
            "forgecore-llm-serving" => "Handles more users/load",
            "forgecore-llm-context" => "Handles longer prompts",
            "forgecore-llm-reliability" => "Fewer wrong or broken outputs",
            "forgecore-diffusion" => "Faster image generation",
            "forgecore-soak" => "Stable over time",
            "forgecore-full" => "Whole workstation score",
            _ => "Benchmark readiness"
        };
    }

    private static string BuildHumanSummary(string id)
    {
        return id switch
        {
            "ollama-short" => "Use this when someone asks whether the model feels snappy.",
            "ollama-medium" => "Use this for normal workstation comparisons after changing a model or setting.",
            "ollama-long" => "Use this to see whether speed drops when the model has to keep generating.",
            "forgecore-smoke" => "Use this first to catch obvious CPU/RAM or install problems.",
            "forgecore-hardware" => "Use this when the question is whether the box itself is fast.",
            "forgecore-graphics" => "Use this when GPU rendering, graphics work, or visual workloads matter.",
            "forgecore-llm-smoke" => "Use this to prove the configured API endpoint and model can answer.",
            "forgecore-llm-serving" => "Use this when multiple requests, agents, or users will hit the same machine.",
            "forgecore-llm-context" => "Use this when your work uses large files, long chats, or huge prompts.",
            "forgecore-llm-reliability" => "Use this when correctness matters more than a flashy speed number.",
            "forgecore-diffusion" => "Use this to compare image-generation latency and VRAM pressure.",
            "forgecore-soak" => "Use this before trusting the workstation for long unattended work.",
            "forgecore-full" => "Use this when you want the broadest before/after workstation comparison.",
            _ => "Use this to inspect benchmark behavior and setup requirements."
        };
    }

    private static string BuildComponentFocus(string id)
    {
        return id switch
        {
            "ollama-short" or "ollama-medium" or "ollama-long" => "Model, endpoint, VRAM/RAM, token speed, latency, energy, cost",
            "forgecore-smoke" => "CPU, RAM, install health, integrity checks, report artifacts",
            "forgecore-hardware" => "CPU, RAM bandwidth, optional Phoronix hardware adapters",
            "forgecore-graphics" => "GPU, Blender/graphics adapters, render time, thermal telemetry",
            "forgecore-llm-smoke" => "OpenAI-compatible endpoint, model auth, streaming, token metrics",
            "forgecore-llm-serving" => "Concurrency, throughput, latency percentiles, success rate",
            "forgecore-llm-context" => "Context length, prefill cost, repeated-prefix timing, memory pressure",
            "forgecore-llm-reliability" => "Tool calls, JSON validity, required fields, deterministic task checks",
            "forgecore-diffusion" => "Image generation, VRAM, warm/cold timing, thermal telemetry",
            "forgecore-soak" => "Sustained CPU/RAM load, thermals, integrity, duration",
            "forgecore-full" => "All enabled benchmark lanes, score, statuses, run.json, report.html",
            _ => "Metrics, requirements, outputs, failures"
        };
    }
}
