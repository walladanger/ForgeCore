using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Lcc.App;
using Lcc.App.Diagnostics;
using Lcc.App.Controls;
using Lcc.Benchmarks;
using Lcc.Contracts;
using Lcc.Telemetry;
using Lcc.Runtime.Ollama;
using Lcc.Agent.Codex;

namespace Lcc.App.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private const int MaxHistoryPoints = 90;
    private const string ComputeAccent = "MetricCompute";
    private const string MemoryAccent = "MetricMemory";
    private const string ThermalAccent = "MetricThermal";
    private const string PowerAccent = "MetricPower";
    private const string LlmAccent = "MetricLlm";
    private const string ErrorAccent = "MetricError";

    private readonly TelemetrySamplingService _samplingService;
    private readonly OllamaRuntimeAdapter _ollamaAdapter;
    private readonly CodexAgentAdapter _codexAdapter;
    private readonly BenchmarkService _benchmarkService;
    private readonly IEnumerable<IHardwareInventoryProvider> _inventoryProviders;
    private readonly ILogger<DashboardViewModel> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private int _optionalPanelCursor;
    private bool _isRestoringProfile;

    public LoadedModelStatus LoadedModel { get; } = new();

    public ObservableCollection<string> DashboardProfileNames { get; } = new() { "Workstation Cockpit" };

    public ObservableCollection<DashboardChartPanel> ChartPanels { get; } = new();

    public ObservableCollection<double> TokensPerSecondHistory { get; } = new();
    public ObservableCollection<double> TtftHistory { get; } = new();
    public ObservableCollection<double> LatencyHistory { get; } = new();
    public ObservableCollection<double> RequestRateHistory { get; } = new();
    public ObservableCollection<double> ErrorRateHistory { get; } = new();
    public ObservableCollection<double> BenchmarkTokensPerSecondHistory { get; } = new();
    public ObservableCollection<double> BenchmarkTtftHistory { get; } = new();
    public ObservableCollection<double> BenchmarkEnergyHistory { get; } = new();
    public ObservableCollection<double> BenchmarkCostHistory { get; } = new();

    [ObservableProperty]
    private double _cpuUtilization;

    [ObservableProperty]
    private double _ramUtilization;

    [ObservableProperty]
    private double _gpuUtilization;

    [ObservableProperty]
    private double _vramUtilization;

    [ObservableProperty]
    private double _gpuTemperature;

    [ObservableProperty]
    private double _gpuPowerWatts;

    [ObservableProperty]
    private double _gpuCoreClockMhz;

    [ObservableProperty]
    private double _gpuMemoryClockMhz;

    [ObservableProperty]
    private double _vramUsedMiB;

    [ObservableProperty]
    private double _vramTotalMiB;

    [ObservableProperty]
    private bool _isSampling;

    [ObservableProperty]
    private string _statusText = "Sampling Active";

    [ObservableProperty]
    private string _buttonText = "Pause Diagnostics";

    [ObservableProperty]
    private string _cpuName = "System Host CPU";

    [ObservableProperty]
    private string _ramName = "Physical Memory";

    [ObservableProperty]
    private string _gpuName = "No NVIDIA GPU Detected";

    [ObservableProperty]
    private string _vramName = "No VRAM Dedicated Memory";

    [ObservableProperty]
    private string _ollamaStatus = "Checking...";

    [ObservableProperty]
    private string _ollamaLoadedModel = "None";

    [ObservableProperty]
    private string _ollamaMemory = "";

    [ObservableProperty]
    private string _codexStatus = "Checking...";

    [ObservableProperty]
    private string _vramUsedText = "0 MiB";

    [ObservableProperty]
    private string _activeProfileName = "Workstation Cockpit";

    [ObservableProperty]
    private string _dashboardStatusText = "Live sensors and proxy telemetry";

    [ObservableProperty]
    private string _selectedPanelTitle = "CPU";

    [ObservableProperty]
    private string _currentTimeWindow = "Last 60-90 seconds";

    [ObservableProperty]
    private string _activeChartMode = "Stacked lanes";

    [ObservableProperty]
    private bool _isLayoutEditing;

    [ObservableProperty]
    private int _activeRequests;

    [ObservableProperty]
    private double _requestsPerMinute;

    [ObservableProperty]
    private double _successRate;

    [ObservableProperty]
    private double _errorRate;

    [ObservableProperty]
    private double _timeToFirstTokenMs;

    [ObservableProperty]
    private double _totalLatencyMs;

    [ObservableProperty]
    private double _outputTokensPerSecond;

    [ObservableProperty]
    private double _promptTokens;

    [ObservableProperty]
    private double _completionTokens;

    [ObservableProperty]
    private double _totalTokens;

    [ObservableProperty]
    private string _streamingState = "unknown";

    [ObservableProperty]
    private double _tokensPerWatt;

    [ObservableProperty]
    private double _tokensPerWh;

    [ObservableProperty]
    private double _millisecondsPerToken;

    [ObservableProperty]
    private double _estimatedRequestCostUsd;

    [ObservableProperty]
    private double _contextPressure;

    [ObservableProperty]
    private double _computePressure;

    [ObservableProperty]
    private string _llmSummaryText = "Waiting for ForgeCore proxy requests.";

    [ObservableProperty]
    private double _latestBenchmarkTokensPerSecond;

    [ObservableProperty]
    private double _latestBenchmarkTtftMs;

    [ObservableProperty]
    private double _latestBenchmarkEnergyWh;

    [ObservableProperty]
    private double _latestBenchmarkCostUsd;

    [ObservableProperty]
    private string _benchmarkSummaryText = "Benchmark history waiting for completed runs.";

    public ObservableCollection<double> CpuHistory { get; } = new();
    public ObservableCollection<double> RamHistory { get; } = new();
    public ObservableCollection<double> GpuHistory { get; } = new();
    public ObservableCollection<double> VramHistory { get; } = new();
    public ObservableCollection<double> PowerHistory { get; } = new();
    public ObservableCollection<double> TemperatureHistory { get; } = new();
    public ObservableCollection<double> CoreClockHistory { get; } = new();
    public ObservableCollection<double> MemoryClockHistory { get; } = new();
    public ObservableCollection<DashboardSensorPanel> SensorPanels { get; } = new();
    public ObservableCollection<MetricSample> HardwareSampleLog { get; } = new();
    public ObservableCollection<InferenceTelemetrySnapshot> InferenceSampleLog { get; } = new();
    public ObservableCollection<BenchmarkRunResult> BenchmarkHistorySnapshot { get; } = new();

    public DashboardViewModel(
        TelemetrySamplingService samplingService,
        OllamaRuntimeAdapter ollamaAdapter,
        CodexAgentAdapter codexAdapter,
        BenchmarkService benchmarkService,
        IEnumerable<IHardwareInventoryProvider> inventoryProviders,
        ILogger<DashboardViewModel> logger)
    {
        _samplingService = samplingService;
        _ollamaAdapter = ollamaAdapter;
        _codexAdapter = codexAdapter;
        _benchmarkService = benchmarkService;
        _inventoryProviders = inventoryProviders;
        _logger = logger;

        _isSampling = _samplingService.IsRunning;
        _statusText = _isSampling ? "Sampling Active" : "Sampling Paused";
        _buttonText = _isSampling ? "Pause Diagnostics" : "Resume Diagnostics";

        BuildSensorPanels();
        BuildChartPanels();
        LoadProfileNames();
        RestoreProfile(ActiveProfileName);
        _samplingService.SamplesReceived += OnSamplesReceived;

        StartBackgroundWork(InitializeHardwareInfoAsync, "Hardware inventory discovery");
        StartBackgroundWork(StartDiscoveryPollingLoop, "Runtime discovery polling");
        StartBackgroundWork(StartInferenceTelemetryPollingLoop, "Inference telemetry polling");
        StartBackgroundWork(StartBenchmarkHistoryPollingLoop, "Benchmark history polling");
    }

    /// <summary>
    /// Runs a background loop and logs any fault, so a dashboard feed that dies is diagnosable
    /// instead of leaving stale values on screen with no trace.
    /// </summary>
    private void StartBackgroundWork(Func<Task> work, string description)
    {
        AppDiagnostics.Observe(Task.Run(work), nameof(DashboardViewModel), description);
    }

    private void BuildSensorPanels()
    {
        SensorPanels.Clear();
        SensorPanels.Add(new DashboardSensorPanel("cpu", "CPU", "SYSTEM LOAD", "%", ComputeAccent, CpuHistory)
        {
            Purpose = "How busy the processor is right now.",
            SensorLine = "Host processor scheduling pressure.",
            ComponentLine = CpuName,
            DetailLine = "Lower idle numbers mean the workstation has CPU room left for background agents, serving, and desktop work.",
            HoverDetail = "CPU load is sampled from Windows performance counters. Watch this with GPU and RAM: high CPU with low GPU can mean the model/runtime is waiting on host-side work."
        });
        SensorPanels.Add(new DashboardSensorPanel("ram", "RAM", "SYSTEM MEMORY", "%", MemoryAccent, RamHistory)
        {
            Purpose = "How much physical memory is occupied.",
            SensorLine = "Physical memory utilization.",
            ComponentLine = RamName,
            DetailLine = "High RAM use can force paging and make every local model feel slower, even when the GPU looks calm.",
            HoverDetail = "RAM utilization comes from Windows memory status. This panel should be read beside VRAM: RAM pressure often appears when models, browsers, and tools compete for host memory."
        });
        SensorPanels.Add(new DashboardSensorPanel("gpu", "GPU", "GRAPHICS LOAD", "%", ComputeAccent, GpuHistory)
        {
            Purpose = "How hard the graphics processor is working.",
            SensorLine = "NVIDIA GPU utilization.",
            ComponentLine = GpuName,
            DetailLine = "Higher numbers mean more graphics, compute, or inference work is actively landing on the GPU.",
            HoverDetail = "GPU utilization is collected through nvidia-smi when available. Compare it with power and clocks: high load plus low clock can point to thermal or power limits."
        });
        SensorPanels.Add(new DashboardSensorPanel("vram", "VRAM", "GRAPHICS MEMORY", "%", MemoryAccent, VramHistory)
        {
            Purpose = "How much dedicated GPU memory is in use.",
            SensorLine = VramUsedText,
            ComponentLine = VramName,
            DetailLine = "When VRAM fills up, larger models may spill into system RAM or fail to load.",
            HoverDetail = "VRAM utilization and used MiB come from NVIDIA telemetry. This is often the most important number for local LLM size, context length, and image-generation workloads."
        });
        SensorPanels.Add(new DashboardSensorPanel("gpu-temp", "GPU TEMP", "THERMALS", "C", ThermalAccent, TemperatureHistory)
        {
            Purpose = "How hot the GPU is running.",
            SensorLine = "Thermal headroom for sustained workloads.",
            ComponentLine = GpuName,
            DetailLine = "Rising temperature during long runs can explain sudden drops in speed or clock rate.",
            HoverDetail = "Temperature is reported by NVIDIA telemetry. Watch this during long benchmarks and diffusion runs; a slow climb can indicate cooling limits."
        });
        SensorPanels.Add(new DashboardSensorPanel("gpu-power", "GPU POWER", "POWER DRAW", "W", PowerAccent, PowerHistory)
        {
            Purpose = "How much electrical power the GPU is drawing.",
            SensorLine = "Instantaneous board power.",
            ComponentLine = GpuName,
            DetailLine = "Power spikes usually line up with active generation, rendering, or compute bursts.",
            HoverDetail = "Power is read from NVIDIA telemetry and is also used by benchmark energy/cost estimates when available."
        });
        SensorPanels.Add(new DashboardSensorPanel("gpu-core-clock", "CORE CLOCK", "GPU SPEED", "MHz", ComputeAccent, CoreClockHistory)
        {
            Purpose = "How fast the GPU core is clocking.",
            SensorLine = "Graphics/compute core frequency.",
            ComponentLine = GpuName,
            DetailLine = "A low clock under high load can mean the card is waiting, throttling, or power constrained.",
            HoverDetail = "Core clock is useful beside utilization, power, and temperature. A healthy busy card usually shows load, power, and clock rising together."
        });
        SensorPanels.Add(new DashboardSensorPanel("gpu-memory-clock", "MEM CLOCK", "VRAM SPEED", "MHz", MemoryAccent, MemoryClockHistory)
        {
            Purpose = "How fast GPU memory is clocking.",
            SensorLine = "Dedicated VRAM clock frequency.",
            ComponentLine = VramName,
            DetailLine = "Memory clock helps explain bandwidth-heavy graphics and long-context behavior.",
            HoverDetail = "Memory clock is reported by NVIDIA telemetry. Read it with VRAM utilization when diagnosing large models, high-resolution graphics, or bandwidth pressure."
        });

        SensorPanels[0].IsSelected = true;
    }

    private void BuildChartPanels()
    {
        ChartPanels.Clear();
        ChartPanels.Add(new DashboardChartPanel(
            "hardware",
            "Hardware Utilization",
            "Separate percent lanes for host load, graphics load, system memory, and dedicated video memory.",
            new ObservableCollection<TimeSeriesChartLane>
            {
                new("CPU", "%", CpuHistory, BrushForGroup(ComputeAccent)),
                new("GPU", "%", GpuHistory, BrushForGroup(ComputeAccent)),
                new("RAM", "%", RamHistory, BrushForGroup(MemoryAccent)),
                new("VRAM", "%", VramHistory, BrushForGroup(MemoryAccent))
            })
        {
            DetailText = "This answers the first non-technical question: is the machine busier because of the processor, the graphics card, or memory pressure?"
        });
        ChartPanels.Add(new DashboardChartPanel(
            "gpu-behavior",
            "GPU Behavior",
            "Power, temperature, core clock, and memory clock each keep their own y-scale.",
            new ObservableCollection<TimeSeriesChartLane>
            {
                new("Power", "W", PowerHistory, BrushForGroup(PowerAccent)),
                new("Temp", "C", TemperatureHistory, BrushForGroup(ThermalAccent)),
                new("Core", "MHz", CoreClockHistory, BrushForGroup(ComputeAccent)),
                new("Memory", "MHz", MemoryClockHistory, BrushForGroup(MemoryAccent))
            })
        {
            DetailText = "If GPU load is high but clocks collapse, the card may be thermally or power limited. If clocks rise and tokens/sec still stays flat, the runtime may be bottlenecked elsewhere."
        });
        ChartPanels.Add(new DashboardChartPanel(
            "llm-inference",
            "LLM Inference",
            "Live proxy traffic: output speed, time to first token, total latency, request rate, and errors.",
            new ObservableCollection<TimeSeriesChartLane>
            {
                new("tok/s", "tok/s", TokensPerSecondHistory, BrushForGroup(LlmAccent)),
                new("TTFT", "ms", TtftHistory, BrushForGroup(LlmAccent)),
                new("Latency", "ms", LatencyHistory, BrushForGroup(LlmAccent)),
                new("Requests", "req/min", RequestRateHistory, BrushForGroup(LlmAccent)),
                new("Errors", "%", ErrorRateHistory, BrushForGroup(ErrorAccent))
            })
        {
            DetailText = "This is the active-model view: faster machine, faster RAM, or more graphics should show up as better tokens/sec, lower TTFT, or lower total latency."
        });
        ChartPanels.Add(new DashboardChartPanel(
            "benchmark-history",
            "Benchmark History",
            "Latest completed runs: tokens/sec, TTFT, attributed energy, and local cost estimate.",
            new ObservableCollection<TimeSeriesChartLane>
            {
                new("tok/s", "tok/s", BenchmarkTokensPerSecondHistory, BrushForGroup(LlmAccent)),
                new("TTFT", "ms", BenchmarkTtftHistory, BrushForGroup(LlmAccent)),
                new("Energy", "Wh", BenchmarkEnergyHistory, BrushForGroup(PowerAccent)),
                new("Cost", "USD", BenchmarkCostHistory, BrushForGroup(PowerAccent))
            })
        {
            DetailText = "This pulls the benchmark page back into Monitor. It is slower moving than live proxy telemetry, but better for comparing profiles and hardware changes."
        });
    }

    private void OnSamplesReceived(IEnumerable<MetricSample> samples)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var list = samples.ToList();
            double? cpu = null, ram = null, gpu = null, vram = null, temp = null, power = null, coreClock = null, memClock = null, vramUsed = null;
            var gpuDeviceCount = list
                .Where(sample => sample.MetricKey.StartsWith("gpu_", StringComparison.OrdinalIgnoreCase) ||
                                 sample.MetricKey.StartsWith("vram_", StringComparison.OrdinalIgnoreCase))
                .Select(sample => sample.DeviceIdentity?.DeviceId ?? sample.DeviceIdentity?.SerialNumber ?? "")
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            foreach (var sample in list)
            {
                HardwareSampleLog.Add(sample);
            }
            while (HardwareSampleLog.Count > 600)
            {
                HardwareSampleLog.RemoveAt(0);
            }

            foreach (var group in list.GroupBy(sample => sample.MetricKey))
            {
                var value = AggregateMetric(group.Key, group.Select(sample => sample.Value));
                switch (group.Key)
                {
                    case "cpu_utilization": cpu = value; break;
                    case "ram_utilization": ram = value; break;
                    case "gpu_utilization": gpu = value; break;
                    case "vram_utilization": vram = value; break;
                    case "vram_used_mib": vramUsed = value; break;
                    case "gpu_temperature": temp = value; break;
                    case "gpu_power_watts": power = value; break;
                    case "gpu_core_clock_mhz": coreClock = value; break;
                    case "gpu_memory_clock_mhz": memClock = value; break;
                }
            }

            if (cpu.HasValue) CpuUtilization = cpu.Value;
            if (ram.HasValue) RamUtilization = ram.Value;
            if (gpu.HasValue) GpuUtilization = gpu.Value;
            if (vram.HasValue) VramUtilization = vram.Value;
            if (vramUsed.HasValue && VramTotalMiB > 0)
            {
                VramUsedMiB = vramUsed.Value;
                VramUsedText = $"{Math.Round(vramUsed.Value)} MiB / {Math.Round(VramTotalMiB)} MiB";
            }
            if (temp.HasValue) GpuTemperature = temp.Value;
            if (power.HasValue) GpuPowerWatts = power.Value;
            if (coreClock.HasValue) GpuCoreClockMhz = coreClock.Value;
            if (memClock.HasValue) GpuMemoryClockMhz = memClock.Value;

            if (cpu.HasValue) PushHistory(CpuHistory, cpu.Value);
            if (ram.HasValue) PushHistory(RamHistory, ram.Value);
            if (gpu.HasValue) PushHistory(GpuHistory, gpu.Value);
            if (vram.HasValue) PushHistory(VramHistory, vram.Value);
            if (power.HasValue) PushHistory(PowerHistory, power.Value);
            if (temp.HasValue) PushHistory(TemperatureHistory, temp.Value);
            if (coreClock.HasValue) PushHistory(CoreClockHistory, coreClock.Value);
            if (memClock.HasValue) PushHistory(MemoryClockHistory, memClock.Value);

            if (gpuDeviceCount > 0 && !GpuName.Contains("visible", StringComparison.OrdinalIgnoreCase))
            {
                GpuName = gpuDeviceCount == 1
                    ? $"{GpuName} (1 NVIDIA GPU visible)"
                    : $"{gpuDeviceCount} NVIDIA GPUs visible";
            }

            RefreshSensorPanels();
        });
    }

    private static double AggregateMetric(string metricKey, IEnumerable<double> values)
    {
        var list = values.ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        return metricKey switch
        {
            "gpu_power_watts" or "vram_used_mib" => list.Sum(),
            "gpu_temperature" => list.Max(),
            _ => list.Average()
        };
    }

    private static void PushHistory(ObservableCollection<double> history, double value)
    {
        history.Add(value);
        while (history.Count > MaxHistoryPoints) history.RemoveAt(0);
    }

    private static IBrush BrushFrom(string color) => new SolidColorBrush(Color.Parse(color));

    private static IBrush BrushForGroup(string accentResourceKey) => new SolidColorBrush(Color.Parse(accentResourceKey switch
    {
        ComputeAccent => "#00F0FF",
        MemoryAccent => "#D800FF",
        ThermalAccent => "#F2B441",
        PowerAccent => "#FF8A00",
        LlmAccent => "#00FF66",
        ErrorAccent => "#D44747",
        _ => "#6E8BFF"
    }));

    public void UpdateVramText(double usedMiB, double totalMiB)
    {
        VramUsedMiB = usedMiB;
        VramTotalMiB = totalMiB;
        VramUsedText = $"{Math.Round(usedMiB)} MiB / {Math.Round(totalMiB)} MiB";
        RefreshSensorPanels();
    }

    private void RefreshSensorPanels()
    {
        UpdatePanel("cpu", CpuUtilization, CpuName, "Windows performance counter", $"Logical processors: {ExtractLogicalProcessorText(CpuName)}");
        UpdatePanel("ram", RamUtilization, RamName, "Windows memory status", $"Physical memory: {RamName}");
        UpdatePanel("gpu", GpuUtilization, GpuName, "NVIDIA SMI utilization (averaged when multiple GPUs are visible)", $"Power {GpuPowerWatts:0.0} W | Temp {GpuTemperature:0} C | Core {GpuCoreClockMhz:0} MHz");
        UpdatePanel("vram", VramUtilization, VramName, VramUsedText, $"Used {VramUsedText} | Memory clock {GpuMemoryClockMhz:0} MHz");
        UpdatePanel("gpu-temp", GpuTemperature, GpuName, "NVIDIA SMI temperature (hottest visible GPU)", $"Power {GpuPowerWatts:0.0} W | Core {GpuCoreClockMhz:0} MHz | Memory {GpuMemoryClockMhz:0} MHz");
        UpdatePanel("gpu-power", GpuPowerWatts, GpuName, "NVIDIA SMI board power (summed when multiple GPUs are visible)", $"Temp {GpuTemperature:0} C | GPU {GpuUtilization:0.0}% | VRAM {VramUtilization:0.0}%");
        UpdatePanel("gpu-core-clock", GpuCoreClockMhz, GpuName, "NVIDIA SMI graphics clock (average visible GPU clock)", $"GPU {GpuUtilization:0.0}% | Power {GpuPowerWatts:0.0} W | Temp {GpuTemperature:0} C");
        UpdatePanel("gpu-memory-clock", GpuMemoryClockMhz, VramName, "NVIDIA SMI memory clock (average visible GPU memory clock)", $"VRAM {VramUtilization:0.0}% | Used {VramUsedText}");
    }

    private void UpdatePanel(string id, double value, string componentLine, string sensorLine, string detailLine)
    {
        var panel = SensorPanels.FirstOrDefault(p => p.Id == id);
        if (panel == null)
        {
            return;
        }

        panel.Value = value;
        panel.ValueText = value.ToString(panel.Unit is "%" ? "0.0" : "0");
        if (id == "gpu-power")
        {
            panel.ValueText = value.ToString("0.0");
        }
        panel.ComponentLine = componentLine;
        panel.SensorLine = sensorLine;
        panel.DetailLine = detailLine;
    }

    private static string ExtractLogicalProcessorText(string cpuName)
    {
        var open = cpuName.IndexOf('(');
        var close = cpuName.IndexOf(')', open + 1);
        return open >= 0 && close > open
            ? cpuName.Substring(open + 1, close - open - 1)
            : "reported by Windows";
    }

    private async Task InitializeHardwareInfoAsync()
    {
        foreach (var provider in _inventoryProviders)
        {
            try
            {
                var devices = await provider.GetDevicesAsync(CancellationToken.None);
                var gpuDevices = devices.Where(device => device.DeviceType == "GPU").ToList();
                foreach (var device in devices)
                {
                    if (device.DeviceType == "CPU")
                    {
                        CpuName = device.Identity.Name;
                    }
                    else if (device.DeviceType == "RAM")
                    {
                        RamName = $"{device.Identity.Name} ({Math.Round((double)device.TotalMemoryBytes / (1024 * 1024 * 1024), 0)} GB)";
                    }
                }

                if (gpuDevices.Count == 1)
                {
                    var device = gpuDevices[0];
                    GpuName = $"{device.Identity.Name} (1 NVIDIA GPU visible)";
                    VramName = $"Dedicated VRAM ({Math.Round((double)device.TotalMemoryBytes / (1024 * 1024 * 1024), 0)} GB)";
                    UpdateVramText(0, device.TotalMemoryBytes / (1024.0 * 1024.0));
                    DashboardStatusText = "Monitor sees 1 NVIDIA GPU through nvidia-smi.";
                }
                else if (gpuDevices.Count > 1)
                {
                    var totalVramBytes = gpuDevices.Sum(device => device.TotalMemoryBytes);
                    GpuName = $"{gpuDevices.Count} NVIDIA GPUs visible";
                    VramName = $"Combined dedicated VRAM ({Math.Round((double)totalVramBytes / (1024 * 1024 * 1024), 0)} GB)";
                    UpdateVramText(0, totalVramBytes / (1024.0 * 1024.0));
                    DashboardStatusText = $"Monitor sees {gpuDevices.Count} NVIDIA GPUs through nvidia-smi.";
                }
                RefreshSensorPanels();
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Hardware inventory provider {Provider} failed.", provider.GetType().Name);
                Dispatcher.UIThread.Post(() =>
                    DashboardStatusText = $"Hardware inventory from {provider.GetType().Name} is unavailable: {exception.Message}");
            }
        }
    }

    private async Task StartDiscoveryPollingLoop()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                bool ollamaOnline = await _ollamaAdapter.CheckOnlineAsync(_cts.Token);
                var loadedModels = await _ollamaAdapter.GetLoadedModelsAsync(_cts.Token);
                bool codexInstalled = _codexAdapter.IsInstalled();
                string ollamaMem = "";
                if (ollamaOnline)
                {
                    var pid = Lcc.Configuration.OllamaConfigurationHandler.FindOllamaProcessId();
                    if (pid.HasValue)
                    {
                        try
                        {
                            using var p = System.Diagnostics.Process.GetProcessById(pid.Value);
                            ollamaMem = $"  {Math.Round(p.WorkingSet64 / (1024.0 * 1024.0))} MB RSS";
                        }
                        catch (Exception exception)
                        {
                            // Process may have exited between check and lookup.
                            _logger.LogDebug(exception, "Could not read memory usage for Ollama process {ProcessId}.", pid.Value);
                        }
                    }
                }

                Dispatcher.UIThread.Post(() =>
                {
                    OllamaStatus = ollamaOnline ? "Online" : "Offline";
                    OllamaLoadedModel = ollamaOnline
                        ? (loadedModels.Any() ? string.Join(", ", loadedModels) : "None (Idle)")
                        : "N/A";
                    OllamaMemory = ollamaMem;
                    CodexStatus = codexInstalled ? "Installed" : "Not Found";
                    LoadedModel.RuntimeName = "Ollama / ForgeCore";
                    LoadedModel.RuntimeState = ollamaOnline ? "Online" : "Offline";
                    LoadedModel.ModelName = OllamaLoadedModel;
                    LoadedModel.ModelState = loadedModels.Any() ? "Running" : "Idle";
                    LoadedModel.Endpoint = "http://127.0.0.1:5271/v1";
                    LoadedModel.MemoryText = string.IsNullOrWhiteSpace(ollamaMem) ? "RSS unavailable" : ollamaMem.Trim();
                    LoadedModel.HealthText = ollamaOnline ? "Backend healthy" : "Backend unavailable";
                    LoadedModel.ContextLength = LoadedModel.ContextLength == "unknown" ? "runtime reported" : LoadedModel.ContextLength;
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Runtime discovery poll failed; the loop keeps running.");
                Dispatcher.UIThread.Post(() =>
                {
                    OllamaStatus = "Unknown";
                    LoadedModel.HealthText = $"Discovery failed: {exception.Message}";
                });
            }

            try
            {
                await Task.Delay(3000, _cts.Token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task StartInferenceTelemetryPollingLoop()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                var json = await _httpClient.GetStringAsync("http://127.0.0.1:5271/api/telemetry/inference/summary", _cts.Token);
                var snapshot = JsonSerializer.Deserialize<InferenceTelemetrySnapshot>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (snapshot is not null)
                {
                    Dispatcher.UIThread.Post(() => ApplyInferenceSnapshot(snapshot));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogDebug(exception, "ForgeCore proxy telemetry poll failed.");
                Dispatcher.UIThread.Post(() =>
                {
                    LlmSummaryText = "ForgeCore proxy telemetry is waiting for the server or the first /v1 request.";
                });
            }

            try
            {
                await Task.Delay(2000, _cts.Token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private void ApplyInferenceSnapshot(InferenceTelemetrySnapshot snapshot)
    {
        ActiveRequests = snapshot.ActiveRequests;
        RequestsPerMinute = snapshot.RequestsPerMinute;
        SuccessRate = snapshot.SuccessRate;
        ErrorRate = snapshot.ErrorRate;
        TimeToFirstTokenMs = snapshot.AverageTimeToFirstTokenMs;
        TotalLatencyMs = snapshot.AverageLatencyMs;
        OutputTokensPerSecond = snapshot.OutputTokensPerSecond;
        PromptTokens = snapshot.PromptTokens;
        CompletionTokens = snapshot.CompletionTokens;
        TotalTokens = snapshot.TotalTokens;
        InferenceSampleLog.Add(snapshot);
        while (InferenceSampleLog.Count > 300)
        {
            InferenceSampleLog.RemoveAt(0);
        }
        StreamingState = snapshot.LastStreaming ? "streaming" : "non-streaming / idle";
        EstimatedRequestCostUsd = snapshot.EstimatedCostUsd;
        TokensPerWatt = GpuPowerWatts > 0 ? OutputTokensPerSecond / GpuPowerWatts : 0;
        TokensPerWh = GpuPowerWatts > 0 ? OutputTokensPerSecond * 3600 / GpuPowerWatts : 0;
        MillisecondsPerToken = OutputTokensPerSecond > 0 ? 1000 / OutputTokensPerSecond : 0;
        ContextPressure = Math.Clamp(VramUtilization * 0.75 + Math.Min(25, PromptTokens / 800), 0, 100);
        ComputePressure = Math.Clamp((GpuUtilization * 0.45) + (Math.Min(100, GpuPowerWatts / 4.5) * 0.25) + (Math.Min(100, OutputTokensPerSecond / 8) * 0.30), 0, 100);

        if (!string.IsNullOrWhiteSpace(snapshot.LastRuntime))
        {
            LoadedModel.RuntimeName = snapshot.LastRuntime;
        }
        if (!string.IsNullOrWhiteSpace(snapshot.LastModel))
        {
            LoadedModel.ModelName = snapshot.LastModel;
            OllamaLoadedModel = snapshot.LastModel;
        }
        LoadedModel.LastRequestText = snapshot.LastRequestUtc.HasValue
            ? $"{snapshot.LastRequestUtc.Value.ToLocalTime():HH:mm:ss}"
            : "none yet";

        PushHistory(TokensPerSecondHistory, OutputTokensPerSecond);
        PushHistory(TtftHistory, TimeToFirstTokenMs);
        PushHistory(LatencyHistory, TotalLatencyMs);
        PushHistory(RequestRateHistory, RequestsPerMinute);
        PushHistory(ErrorRateHistory, ErrorRate);

        LlmSummaryText =
            $"{ActiveRequests} active | {RequestsPerMinute:0.0} req/min | {OutputTokensPerSecond:0.0} tok/s | TTFT {TimeToFirstTokenMs:0} ms | {SuccessRate:0.#}% success";

        UpdatePanel("llm-tps", OutputTokensPerSecond, LoadedModel.ModelName, "ForgeCore proxy /v1 telemetry", $"TTFT {TimeToFirstTokenMs:0} ms | latency {TotalLatencyMs:0} ms | active {ActiveRequests}");
        UpdatePanel("llm-ttft", TimeToFirstTokenMs, LoadedModel.ModelName, "First response chunk timing", $"Lower is better. {RequestsPerMinute:0.0} requests/min currently.");
        UpdatePanel("llm-requests", RequestsPerMinute, LoadedModel.RuntimeName, "Rolling request rate", $"Success {SuccessRate:0.#}% | errors {ErrorRate:0.#}% | streaming {StreamingState}");
        UpdatePanel("llm-efficiency", TokensPerWatt, GpuName, "Derived tokens per watt", $"Compute pressure {ComputePressure:0.#}% | context pressure {ContextPressure:0.#}% | not a tensor-core reading.");
    }

    private async Task StartBenchmarkHistoryPollingLoop()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                var runs = await _benchmarkService.GetRecentRunsAsync(50, _cts.Token);
                Dispatcher.UIThread.Post(() => ApplyBenchmarkHistory(runs));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Benchmark history poll failed.");
                Dispatcher.UIThread.Post(() =>
                {
                    BenchmarkSummaryText = $"Benchmark history is unavailable right now: {exception.Message}";
                });
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), _cts.Token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private void ApplyBenchmarkHistory(IReadOnlyCollection<BenchmarkRunResult> runs)
    {
        var completed = runs
            .Where(run => run.IsCompleted)
            .OrderBy(run => run.StartedAt)
            .ToList();
        BenchmarkHistorySnapshot.Clear();
        foreach (var run in completed.TakeLast(200))
        {
            BenchmarkHistorySnapshot.Add(run);
        }
        if (completed.Count == 0)
        {
            BenchmarkSummaryText = "Benchmark history waiting for completed runs.";
            return;
        }

        var latest = completed[^1];
        LatestBenchmarkTokensPerSecond = latest.TokensPerSecond;
        LatestBenchmarkTtftMs = latest.TimeToFirstTokenMs;
        LatestBenchmarkEnergyWh = latest.AttributedEnergyWattHours > 0 ? latest.AttributedEnergyWattHours : latest.EnergyWattHours;
        LatestBenchmarkCostUsd = latest.EstimatedCostUsd;

        ResetHistory(BenchmarkTokensPerSecondHistory, completed.Select(run => run.TokensPerSecond));
        ResetHistory(BenchmarkTtftHistory, completed.Select(run => run.TimeToFirstTokenMs));
        ResetHistory(BenchmarkEnergyHistory, completed.Select(run => run.AttributedEnergyWattHours > 0 ? run.AttributedEnergyWattHours : run.EnergyWattHours));
        ResetHistory(BenchmarkCostHistory, completed.Select(run => run.EstimatedCostUsd));

        var best = completed.OrderByDescending(run => run.TokensPerSecond).First();
        var delta = best.TokensPerSecond > 0
            ? (latest.TokensPerSecond - best.TokensPerSecond) / best.TokensPerSecond * 100
            : 0;
        BenchmarkSummaryText =
            $"Latest benchmark {latest.TokensPerSecond:0.0} tok/s, TTFT {latest.TimeToFirstTokenMs:0} ms, {LatestBenchmarkEnergyWh:0.####} Wh, ${latest.EstimatedCostUsd:0.######}; {delta:0.#}% vs best.";

        UpdatePanel("benchmark-latest", LatestBenchmarkTokensPerSecond, latest.Model, "Benchmark storage", $"TTFT {LatestBenchmarkTtftMs:0} ms | energy {LatestBenchmarkEnergyWh:0.####} Wh | cost ${LatestBenchmarkCostUsd:0.######}");
    }

    private static void ResetHistory(ObservableCollection<double> history, IEnumerable<double> values)
    {
        history.Clear();
        foreach (var value in values.TakeLast(MaxHistoryPoints))
        {
            history.Add(value);
        }
    }

    [RelayCommand]
    private async Task ToggleSampling()
    {
        if (_samplingService.IsRunning)
        {
            await _samplingService.StopAsync();
            IsSampling = false;
            StatusText = "Sampling Paused";
            ButtonText = "Resume Diagnostics";
        }
        else
        {
            _samplingService.Start();
            IsSampling = true;
            StatusText = "Sampling Active";
            ButtonText = "Pause Diagnostics";
        }
    }

    [RelayCommand]
    private void AddPanel()
    {
        var optionalPanels = CreateOptionalPanels();
        for (var i = 0; i < optionalPanels.Count; i++)
        {
            var candidate = optionalPanels[(_optionalPanelCursor + i) % optionalPanels.Count];
            if (SensorPanels.All(panel => panel.Id != candidate.Id))
            {
                SensorPanels.Add(candidate);
                SelectSensorPanel(candidate);
                _optionalPanelCursor++;
                DashboardStatusText = $"Added panel: {candidate.Title}";
                AutoSaveProfile();
                return;
            }
        }

        DashboardStatusText = "All default and LLM panels are already visible.";
    }

    [RelayCommand]
    private void RemoveSelectedPanel()
    {
        var selected = SensorPanels.FirstOrDefault(panel => panel.IsSelected);
        if (selected is null)
        {
            DashboardStatusText = "Select a panel before removing it.";
            return;
        }

        if (SensorPanels.Count <= 4)
        {
            DashboardStatusText = "Keep at least four panels visible so the dashboard remains useful.";
            return;
        }

        SensorPanels.Remove(selected);
        SelectSensorPanel(SensorPanels.First());
        DashboardStatusText = $"Removed panel: {selected.Title}";
        AutoSaveProfile();
    }

    [RelayCommand]
    private void MoveSelectedPanelUp()
    {
        MoveSelectedPanel(-1);
    }

    [RelayCommand]
    private void MoveSelectedPanelDown()
    {
        MoveSelectedPanel(1);
    }

    private void MoveSelectedPanel(int offset)
    {
        var selected = SensorPanels.FirstOrDefault(panel => panel.IsSelected);
        if (selected is null)
        {
            DashboardStatusText = "Select a panel before reordering.";
            return;
        }

        var index = SensorPanels.IndexOf(selected);
        var target = index + offset;
        if (target < 0 || target >= SensorPanels.Count)
        {
            DashboardStatusText = offset < 0 ? "Selected panel is already first." : "Selected panel is already last.";
            return;
        }

        SensorPanels.Move(index, target);
        SelectSensorPanel(selected);
        DashboardStatusText = $"Moved {selected.Title} to position {target + 1}.";
        AutoSaveProfile();
    }

    [RelayCommand]
    private async Task SaveProfile()
    {
        var path = Path.Combine(GetDashboardSettingsDirectory(), $"{SanitizeFileName(ActiveProfileName)}.json");
        var profile = CreateCurrentProfile();
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(profile, JsonOptions), _cts.Token);
        if (!DashboardProfileNames.Contains(profile.Name))
        {
            DashboardProfileNames.Add(profile.Name);
        }
        DashboardStatusText = $"Saved profile to {path}";
    }

    [RelayCommand]
    private void ToggleLayoutEdit()
    {
        IsLayoutEditing = !IsLayoutEditing;
        DashboardStatusText = IsLayoutEditing
            ? "Layout edit mode enabled. Select a panel, move it up/down, add/remove panels, then save."
            : "Layout edit mode disabled.";
    }

    partial void OnActiveProfileNameChanged(string value)
    {
        if (_isRestoringProfile)
        {
            return;
        }

        RestoreProfile(value);
    }

    [RelayCommand]
    private async Task ExportJsonProfile()
    {
        var path = Path.Combine(GetExportDirectory(), AppVersion.ArtifactName("dashboard-profile", "json"));
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(CreateCurrentProfile(), JsonOptions), _cts.Token);
        DashboardStatusText = $"Exported JSON profile to {path}";
    }

    [RelayCommand]
    private async Task ExportCsv()
    {
        var path = Path.Combine(GetExportDirectory(), AppVersion.ArtifactName("dashboard-metrics", "csv"));
        var builder = new StringBuilder();
        builder.AppendLine("panel,metric,value,unit,source,detail");
        foreach (var panel in SensorPanels)
        {
            builder.AppendLine(string.Join(",",
                Csv(panel.Title),
                Csv(panel.Id),
                panel.Value.ToString("0.###", CultureInfo.InvariantCulture),
                Csv(panel.Unit),
                Csv(panel.SensorLine),
                Csv(panel.DetailLine)));
        }

        builder.AppendLine();
        builder.AppendLine("llm_metric,value,unit");
        builder.AppendLine($"active_requests,{ActiveRequests},requests");
        builder.AppendLine($"requests_per_minute,{RequestsPerMinute:0.###},requests/min");
        builder.AppendLine($"output_tokens_per_second,{OutputTokensPerSecond:0.###},tok/s");
        builder.AppendLine($"ttft,{TimeToFirstTokenMs:0.###},ms");
        builder.AppendLine($"total_latency,{TotalLatencyMs:0.###},ms");
        builder.AppendLine($"tokens_per_watt,{TokensPerWatt:0.###},tok/W");
        builder.AppendLine();
        builder.AppendLine("benchmark_metric,value,unit");
        builder.AppendLine($"latest_tokens_per_second,{LatestBenchmarkTokensPerSecond:0.###},tok/s");
        builder.AppendLine($"latest_ttft,{LatestBenchmarkTtftMs:0.###},ms");
        builder.AppendLine($"latest_energy,{LatestBenchmarkEnergyWh:0.######},Wh");
        builder.AppendLine($"latest_cost,{LatestBenchmarkCostUsd:0.######},USD");
        await File.WriteAllTextAsync(path, builder.ToString(), _cts.Token);
        DashboardStatusText = $"Exported CSV metrics to {path}";
    }

    [RelayCommand]
    private async Task ExportExcel()
    {
        var path = Path.Combine(GetExportDirectory(), AppVersion.ArtifactName("dashboard", "xlsx"));
        await Task.Run(() => WriteXlsx(path), _cts.Token);
        DashboardStatusText = $"Exported Excel workbook to {path}";
    }

    [RelayCommand]
    private async Task ExportPdf()
    {
        var path = Path.Combine(GetExportDirectory(), AppVersion.ArtifactName("dashboard", "pdf"));
        await File.WriteAllBytesAsync(path, BuildPdfReport(), _cts.Token);
        DashboardStatusText = $"Exported PDF report to {path}";
    }

    public void Dispose()
    {
        _samplingService.SamplesReceived -= OnSamplesReceived;
        _cts.Cancel();
        _cts.Dispose();
        _httpClient.Dispose();
    }

    public void SelectSensorPanel(DashboardSensorPanel panel)
    {
        foreach (var item in SensorPanels)
        {
            item.IsSelected = ReferenceEquals(item, panel);
        }
        SelectedPanelTitle = panel.Title;
    }

    public void NotifyPanelSettingsChanged(DashboardSensorPanel panel, string change)
    {
        SelectSensorPanel(panel);
        DashboardStatusText = $"{panel.Title} {change}";
        AutoSaveProfile();
    }

    public void NotifyChartSettingsViewed(DashboardChartPanel panel)
    {
        DashboardStatusText = $"{panel.Title} updated. Showing {panel.Lanes.Count} lane(s) in {panel.ViewMode}.";
        AutoSaveProfile();
    }

    private IReadOnlyList<DashboardSensorPanel> CreateOptionalPanels() =>
        new[]
        {
            new DashboardSensorPanel("llm-tps", "LLM TOK/S", "ACTIVE MODEL SPEED", "tok/s", LlmAccent, TokensPerSecondHistory)
            {
                Purpose = "How many completion tokens the loaded model is producing per second.",
                SensorLine = "ForgeCore proxy usage and timing.",
                ComponentLine = LoadedModel.ModelName,
                DetailLine = "This is the easiest speed number for most users: bigger is faster.",
                HoverDetail = "Tokens/sec is calculated from proxied OpenAI-compatible responses. When usage data is missing, ForgeCore falls back to observed streaming chunks."
            },
            new DashboardSensorPanel("llm-ttft", "LLM TTFT", "FIRST TOKEN DELAY", "ms", LlmAccent, TtftHistory)
            {
                Purpose = "How long users wait before the first token appears.",
                SensorLine = "First response chunk timing.",
                ComponentLine = LoadedModel.RuntimeName,
                DetailLine = "Lower means the model starts answering sooner.",
                HoverDetail = "TTFT includes runtime scheduling, prompt processing, model warmup, and the first streamed response chunk."
            },
            new DashboardSensorPanel("llm-requests", "REQUESTS", "PROXY LOAD", "req/min", LlmAccent, RequestRateHistory)
            {
                Purpose = "How busy ForgeCore is as a local LLM endpoint.",
                SensorLine = "Rolling request rate.",
                ComponentLine = LoadedModel.Endpoint,
                DetailLine = "Watch this beside active requests and error rate when several tools share the endpoint.",
                HoverDetail = "Request load counts proxied /v1 calls over the recent rolling telemetry window."
            },
            new DashboardSensorPanel("llm-efficiency", "TOK/W", "WORK PER WATT", "tok/W", LlmAccent, TokensPerSecondHistory)
            {
                Purpose = "A derived efficiency score: output speed divided by GPU power.",
                SensorLine = "Derived from tok/s and GPU watts.",
                ComponentLine = GpuName,
                DetailLine = "Useful for comparing profiles, not a hardware tensor-core reading.",
                HoverDetail = "Tokens per watt rises when generation gets faster without pulling much more power. It is derived telemetry, clearly separate from true sensor data."
            },
            new DashboardSensorPanel("benchmark-latest", "BENCH TOK/S", "LATEST TEST RUN", "tok/s", LlmAccent, BenchmarkTokensPerSecondHistory)
            {
                Purpose = "The newest completed benchmark speed from the Benchmark page.",
                SensorLine = "Benchmark storage",
                ComponentLine = LoadedModel.ModelName,
                DetailLine = "Use this to compare profiles and hardware changes after controlled runs.",
                HoverDetail = "Benchmark results move slower than live proxy telemetry but are better for apples-to-apples workstation setup decisions: faster machine, faster RAM, more graphics, lower TTFT, lower energy."
            }
        };

    private DashboardSensorPanel? CreatePanelById(string id)
    {
        var defaultPanels = new Dictionary<string, Func<DashboardSensorPanel>>(StringComparer.OrdinalIgnoreCase)
        {
            ["cpu"] = () => new DashboardSensorPanel("cpu", "CPU", "SYSTEM LOAD", "%", ComputeAccent, CpuHistory)
            {
                Purpose = "How busy the processor is right now.",
                SensorLine = "Host processor scheduling pressure.",
                ComponentLine = CpuName,
                DetailLine = "Lower idle numbers mean the workstation has CPU room left for background agents, serving, and desktop work.",
                HoverDetail = "CPU load is sampled from Windows performance counters. Watch this with GPU and RAM: high CPU with low GPU can mean the model/runtime is waiting on host-side work."
            },
            ["ram"] = () => new DashboardSensorPanel("ram", "RAM", "SYSTEM MEMORY", "%", MemoryAccent, RamHistory)
            {
                Purpose = "How much physical memory is occupied.",
                SensorLine = "Physical memory utilization.",
                ComponentLine = RamName,
                DetailLine = "High RAM use can force paging and make every local model feel slower, even when the GPU looks calm.",
                HoverDetail = "RAM utilization comes from Windows memory status. This panel should be read beside VRAM: RAM pressure often appears when models, browsers, and tools compete for host memory."
            },
            ["gpu"] = () => new DashboardSensorPanel("gpu", "GPU", "GRAPHICS LOAD", "%", ComputeAccent, GpuHistory)
            {
                Purpose = "How hard the graphics processor is working.",
                SensorLine = "NVIDIA GPU utilization.",
                ComponentLine = GpuName,
                DetailLine = "Higher numbers mean more graphics, compute, or inference work is actively landing on the GPU.",
                HoverDetail = "GPU utilization is collected through nvidia-smi when available. With multiple visible GPUs this panel reports the average utilization across sampled cards."
            },
            ["vram"] = () => new DashboardSensorPanel("vram", "VRAM", "GRAPHICS MEMORY", "%", MemoryAccent, VramHistory)
            {
                Purpose = "How much dedicated GPU memory is in use.",
                SensorLine = VramUsedText,
                ComponentLine = VramName,
                DetailLine = "When VRAM fills up, larger models may spill into system RAM or fail to load.",
                HoverDetail = "VRAM utilization and used MiB come from NVIDIA telemetry. With multiple visible GPUs, used memory is summed and percent is averaged."
            },
            ["gpu-temp"] = () => new DashboardSensorPanel("gpu-temp", "GPU TEMP", "THERMALS", "C", ThermalAccent, TemperatureHistory)
            {
                Purpose = "How hot the GPU is running.",
                SensorLine = "Thermal headroom for sustained workloads.",
                ComponentLine = GpuName,
                DetailLine = "Rising temperature during long runs can explain sudden drops in speed or clock rate.",
                HoverDetail = "Temperature is reported by NVIDIA telemetry. With multiple visible GPUs this panel shows the hottest sampled card."
            },
            ["gpu-power"] = () => new DashboardSensorPanel("gpu-power", "GPU POWER", "POWER DRAW", "W", PowerAccent, PowerHistory)
            {
                Purpose = "How much electrical power the GPU is drawing.",
                SensorLine = "Instantaneous board power.",
                ComponentLine = GpuName,
                DetailLine = "Power spikes usually line up with active generation, rendering, or compute bursts.",
                HoverDetail = "Power is read from NVIDIA telemetry. With multiple visible GPUs this panel sums board power across sampled cards."
            },
            ["gpu-core-clock"] = () => new DashboardSensorPanel("gpu-core-clock", "CORE CLOCK", "GPU SPEED", "MHz", ComputeAccent, CoreClockHistory)
            {
                Purpose = "How fast the GPU core is clocking.",
                SensorLine = "Graphics/compute core frequency.",
                ComponentLine = GpuName,
                DetailLine = "A low clock under high load can mean the card is waiting, throttling, or power constrained.",
                HoverDetail = "Core clock is useful beside utilization, power, and temperature. Multiple visible GPUs are averaged."
            },
            ["gpu-memory-clock"] = () => new DashboardSensorPanel("gpu-memory-clock", "MEM CLOCK", "VRAM SPEED", "MHz", MemoryAccent, MemoryClockHistory)
            {
                Purpose = "How fast GPU memory is clocking.",
                SensorLine = "Dedicated VRAM clock frequency.",
                ComponentLine = VramName,
                DetailLine = "Memory clock helps explain bandwidth-heavy graphics and long-context behavior.",
                HoverDetail = "Memory clock is reported by NVIDIA telemetry. Multiple visible GPUs are averaged."
            }
        };

        if (defaultPanels.TryGetValue(id, out var factory))
        {
            return factory();
        }

        return CreateOptionalPanels().FirstOrDefault(panel => string.Equals(panel.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private void RestoreProfile(string profileName)
    {
        try
        {
            var path = Path.Combine(GetDashboardSettingsDirectory(), $"{SanitizeFileName(profileName)}.json");
            if (!File.Exists(path))
            {
                return;
            }

            var profile = JsonSerializer.Deserialize<DashboardProfile>(File.ReadAllText(path), JsonOptions);
            if (profile?.Panels.Count > 0)
            {
                _isRestoringProfile = true;
                SensorPanels.Clear();
                foreach (var definition in profile.Panels.OrderBy(panel => panel.GridRow).ThenBy(panel => panel.GridColumn))
                {
                    var panel = CreatePanelById(definition.Id);
                    if (panel != null && SensorPanels.All(existing => existing.Id != panel.Id))
                    {
                        panel.ViewMode = string.IsNullOrWhiteSpace(definition.ViewMode) ? panel.ViewMode : definition.ViewMode;
                        panel.SensorSourceOverride = definition.SensorSource;
                        SensorPanels.Add(panel);
                    }
                }

                if (SensorPanels.Count < 4)
                {
                    BuildSensorPanels();
                }

                SelectSensorPanel(SensorPanels.First());
                ActiveProfileName = profile.Name;
                DashboardStatusText = $"Restored dashboard layout from {path}";
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not restore dashboard profile {Profile}.", profileName);
            DashboardStatusText = $"Could not restore dashboard profile: {ex.Message}";
        }
        finally
        {
            _isRestoringProfile = false;
        }
    }

    private void AutoSaveProfile()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var path = Path.Combine(GetDashboardSettingsDirectory(), $"{SanitizeFileName(ActiveProfileName)}.json");
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(CreateCurrentProfile(), JsonOptions), _cts.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Layout auto-save is best effort; explicit Save Profile reports errors through the UI path.
                _logger.LogWarning(exception, "Dashboard layout auto-save failed for profile {Profile}.", ActiveProfileName);
            }
        });
    }

    private void LoadProfileNames()
    {
        try
        {
            var directory = GetDashboardSettingsDirectory();
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!DashboardProfileNames.Contains(name))
                {
                    DashboardProfileNames.Add(name);
                }
            }
        }
        catch (Exception exception)
        {
            // Profile discovery should never block the live dashboard.
            _logger.LogWarning(exception, "Could not enumerate saved dashboard profiles.");
        }
    }

    private DashboardProfile CreateCurrentProfile()
    {
        var now = DateTimeOffset.UtcNow;
        return new DashboardProfile
        {
            Id = SanitizeFileName(ActiveProfileName).ToLowerInvariant(),
            Name = ActiveProfileName,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
            Panels = SensorPanels.Select((panel, index) => new DashboardPanelDefinition
            {
                Id = panel.Id,
                Title = panel.Title,
                MetricKey = panel.Id,
                Unit = panel.Unit,
                PanelKind = panel.Id.StartsWith("llm-", StringComparison.OrdinalIgnoreCase) ? "llm" : "hardware",
                ViewMode = panel.ViewMode,
                SensorSource = string.IsNullOrWhiteSpace(panel.SensorSourceOverride) ? panel.SensorLine : panel.SensorSourceOverride,
                GridColumn = index % 4,
                GridRow = index / 4,
                ColumnSpan = 1,
                RowSpan = 1
            }).ToList(),
            ChartWidgets = ChartPanels.Select((panel, index) => new DashboardChartWidget
            {
                Id = panel.Id,
                Title = panel.Title,
                Mode = "stacked-lanes",
                GridColumn = (index % 2) * 6,
                GridRow = index / 2,
                ColumnSpan = 6,
                RowSpan = 2,
                Metrics = panel.Lanes.Select(lane => $"{lane.Label}:{lane.Unit}").ToList()
            }).ToList(),
            LayoutItems = SensorPanels.Select((panel, index) => new DashboardLayoutItem
            {
                Id = panel.Id,
                GridColumn = index % 4,
                GridRow = index / 4,
                ColumnSpan = 3,
                RowSpan = 1
            }).ToList()
        };
    }

    private static string GetDashboardSettingsDirectory()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ForgeCoreFoundry",
            "dashboard-profiles");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string GetExportDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var directory = Path.Combine(string.IsNullOrWhiteSpace(documents) ? Environment.CurrentDirectory : documents, "ForgeCore Exports");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(ch => invalid.Contains(ch) ? '-' : ch).ToArray();
        var sanitized = new string(chars).Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? "dashboard-profile" : sanitized;
    }

    private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private void WriteXlsx(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var sheets = new[]
        {
            ("Dashboard Summary", BuildSummaryRows()),
            ("Hardware Samples", BuildHardwareSampleRows()),
            ("LLM Telemetry", BuildLlmTelemetryRows()),
            ("Benchmark History", BuildBenchmarkHistoryRows())
        };
        WriteEntry(archive, "[Content_Types].xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/worksheets/sheet3.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/worksheets/sheet4.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """);
        WriteEntry(archive, "_rels/.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);
        WriteEntry(archive, "xl/workbook.xml", BuildWorkbookXml(sheets.Select((sheet, index) => (sheet.Item1, index + 1))));
        WriteEntry(archive, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml(sheets.Length));
        for (var i = 0; i < sheets.Length; i++)
        {
            WriteEntry(archive, $"xl/worksheets/sheet{i + 1}.xml", BuildWorksheetXml(sheets[i].Item2));
        }
    }

    private IEnumerable<string[]> BuildSummaryRows()
    {
        var rows = new List<string[]>
        {
            new[] { "Section", "Metric", "Value", "Unit", "Detail" },
            new[] { "Model", "Runtime", LoadedModel.RuntimeName, "", LoadedModel.HealthText },
            new[] { "Model", "Loaded model", LoadedModel.ModelName, "", LoadedModel.ModelState },
            new[] { "LLM", "Output speed", OutputTokensPerSecond.ToString("0.###", CultureInfo.InvariantCulture), "tok/s", LlmSummaryText },
            new[] { "LLM", "TTFT", TimeToFirstTokenMs.ToString("0.###", CultureInfo.InvariantCulture), "ms", "Time to first token" },
            new[] { "LLM", "Latency", TotalLatencyMs.ToString("0.###", CultureInfo.InvariantCulture), "ms", "Total request latency" },
            new[] { "Benchmark", "Latest speed", LatestBenchmarkTokensPerSecond.ToString("0.###", CultureInfo.InvariantCulture), "tok/s", BenchmarkSummaryText },
            new[] { "Benchmark", "Latest TTFT", LatestBenchmarkTtftMs.ToString("0.###", CultureInfo.InvariantCulture), "ms", "Controlled benchmark time to first token" },
            new[] { "Benchmark", "Latest energy", LatestBenchmarkEnergyWh.ToString("0.######", CultureInfo.InvariantCulture), "Wh", "Attributed energy when available" },
            new[] { "Benchmark", "Latest cost", LatestBenchmarkCostUsd.ToString("0.######", CultureInfo.InvariantCulture), "USD", "Local electricity estimate" }
        };
        rows.AddRange(SensorPanels.Select(panel => new[]
        {
            "Hardware",
            panel.Title,
            panel.Value.ToString("0.###", CultureInfo.InvariantCulture),
            panel.Unit,
            panel.DetailLine
        }));
        rows.Add(new[] { "Unavailable", "Tensor core utilization", "Unavailable", "", "Not reported unless real NVIDIA/NVML/DCGM counters are integrated." });
        rows.Add(new[] { "Unavailable", "MFLOPS/TOPS", "Unavailable", "", "ForgeCore does not fabricate these counters from utilization or clock speed." });
        return rows;
    }

    private IEnumerable<string[]> BuildHardwareSampleRows()
    {
        yield return new[] { "TimestampUtc", "Metric", "Value", "Device", "Confidence" };
        foreach (var sample in HardwareSampleLog.TakeLast(500))
        {
            yield return new[]
            {
                sample.Timestamp.ToString("o", CultureInfo.InvariantCulture),
                sample.MetricKey,
                sample.Value.ToString("0.###", CultureInfo.InvariantCulture),
                sample.DeviceIdentity?.Name ?? "system",
                sample.Confidence.ToString("0.###", CultureInfo.InvariantCulture)
            };
        }
    }

    private IEnumerable<string[]> BuildLlmTelemetryRows()
    {
        yield return new[] { "LastRequestUtc", "Runtime", "Model", "ActiveRequests", "RequestsPerMinute", "SuccessRate", "ErrorRate", "OutputTokensPerSecond", "TTFTMs", "LatencyMs", "PromptTokens", "CompletionTokens", "TotalTokens", "EstimatedCostUsd" };
        foreach (var sample in InferenceSampleLog.TakeLast(250))
        {
            yield return new[]
            {
                sample.LastRequestUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "",
                sample.LastRuntime,
                sample.LastModel,
                sample.ActiveRequests.ToString(CultureInfo.InvariantCulture),
                sample.RequestsPerMinute.ToString("0.###", CultureInfo.InvariantCulture),
                sample.SuccessRate.ToString("0.###", CultureInfo.InvariantCulture),
                sample.ErrorRate.ToString("0.###", CultureInfo.InvariantCulture),
                sample.OutputTokensPerSecond.ToString("0.###", CultureInfo.InvariantCulture),
                sample.AverageTimeToFirstTokenMs.ToString("0.###", CultureInfo.InvariantCulture),
                sample.AverageLatencyMs.ToString("0.###", CultureInfo.InvariantCulture),
                sample.PromptTokens.ToString("0.###", CultureInfo.InvariantCulture),
                sample.CompletionTokens.ToString("0.###", CultureInfo.InvariantCulture),
                sample.TotalTokens.ToString("0.###", CultureInfo.InvariantCulture),
                sample.EstimatedCostUsd.ToString("0.######", CultureInfo.InvariantCulture)
            };
        }
    }

    private IEnumerable<string[]> BuildBenchmarkHistoryRows()
    {
        yield return new[] { "StartedAtUtc", "Definition", "Runtime", "Model", "TokensPerSecond", "TTFTMs", "TotalDurationMs", "GeneratedTokens", "PromptTokens", "AvgPowerW", "PeakPowerW", "AttributedEnergyWh", "EnergyWh", "EstimatedCostUsd", "PowerSource" };
        foreach (var run in BenchmarkHistorySnapshot.TakeLast(200))
        {
            yield return new[]
            {
                run.StartedAt.ToString("o", CultureInfo.InvariantCulture),
                run.DefinitionName,
                run.RuntimeName,
                run.Model,
                run.TokensPerSecond.ToString("0.###", CultureInfo.InvariantCulture),
                run.TimeToFirstTokenMs.ToString("0.###", CultureInfo.InvariantCulture),
                run.TotalDurationMs.ToString("0.###", CultureInfo.InvariantCulture),
                run.GeneratedTokens.ToString(CultureInfo.InvariantCulture),
                run.PromptTokens.ToString(CultureInfo.InvariantCulture),
                run.AvgPowerWatts.ToString("0.###", CultureInfo.InvariantCulture),
                run.PeakPowerWatts.ToString("0.###", CultureInfo.InvariantCulture),
                run.AttributedEnergyWattHours.ToString("0.######", CultureInfo.InvariantCulture),
                run.EnergyWattHours.ToString("0.######", CultureInfo.InvariantCulture),
                run.EstimatedCostUsd.ToString("0.######", CultureInfo.InvariantCulture),
                run.PowerSource
            };
        }
    }

    private static string BuildWorkbookXml(IEnumerable<(string Name, int Index)> sheets)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.AppendLine("""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        foreach (var sheet in sheets)
        {
            builder.Append("<sheet name=\"")
                .Append(System.Security.SecurityElement.Escape(sheet.Name))
                .Append("\" sheetId=\"")
                .Append(sheet.Index)
                .Append("\" r:id=\"rId")
                .Append(sheet.Index)
                .AppendLine("\"/>");
        }
        builder.AppendLine("</sheets></workbook>");
        return builder.ToString();
    }

    private static string BuildWorkbookRelsXml(int sheetCount)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 1; i <= sheetCount; i++)
        {
            builder.Append("<Relationship Id=\"rId")
                .Append(i)
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                .Append(i)
                .AppendLine(".xml\"/>");
        }
        builder.AppendLine("</Relationships>");
        return builder.ToString();
    }

    private static string BuildWorksheetXml(IEnumerable<string[]> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.AppendLine("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        var materialized = rows.ToList();
        for (var rowIndex = 0; rowIndex < materialized.Count; rowIndex++)
        {
            builder.Append("<row r=\"").Append(rowIndex + 1).Append("\">");
            for (var columnIndex = 0; columnIndex < materialized[rowIndex].Length; columnIndex++)
            {
                builder.Append("<c r=\"").Append(ToColumnName(columnIndex)).Append(rowIndex + 1).Append("\" t=\"inlineStr\"><is><t>")
                    .Append(System.Security.SecurityElement.Escape(materialized[rowIndex][columnIndex]))
                    .Append("</t></is></c>");
            }
            builder.AppendLine("</row>");
        }
        builder.AppendLine("</sheetData></worksheet>");
        return builder.ToString();
    }

    private static string ToColumnName(int index)
    {
        var dividend = index + 1;
        var columnName = "";
        while (dividend > 0)
        {
            var modulo = (dividend - 1) % 26;
            columnName = Convert.ToChar('A' + modulo) + columnName;
            dividend = (dividend - modulo) / 26;
        }
        return columnName;
    }

    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private byte[] BuildPdfReport()
    {
        var content = new StringBuilder();
        content.AppendLine("0.050 0.065 0.090 rg 0 0 612 792 re f");
        content.AppendLine("0.430 0.545 1.000 rg 0 742 612 50 re f");
        content.AppendLine("0.000 0.659 0.471 rg 38 701 160 5 re f");
        content.AppendLine("0.835 0.278 0.278 rg 214 701 160 5 re f");
        content.AppendLine("0.831 0.000 1.000 rg 390 701 160 5 re f");
        DrawPdfText(content, "ForgeCore Monitor Dashboard", 38, 758, 20, true, "1 1 1");
        DrawPdfText(content, $"Generated {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}", 390, 762, 9, false, "1 1 1");
        DrawPdfText(content, $"Profile: {ActiveProfileName}", 38, 720, 11, true, "0.88 0.93 1");
        DrawPdfText(content, $"Runtime: {LoadedModel.RuntimeName} | {LoadedModel.HealthText}", 38, 684, 12, true, "0.88 0.93 1");
        DrawPdfText(content, $"Model: {LoadedModel.ModelName} ({LoadedModel.ModelState})", 38, 666, 10, false, "0.66 0.72 0.80");
        DrawPdfText(content, $"Endpoint: {LoadedModel.Endpoint}", 38, 650, 9, false, "0.45 0.50 0.60");

        DrawPdfSection(content, "Hardware", 38, 608);
        DrawPdfText(content, $"CPU {CpuUtilization:0.0}%   RAM {RamUtilization:0.0}%   GPU {GpuUtilization:0.0}%   VRAM {VramUtilization:0.0}%", 52, 582, 12, true, "0.88 0.93 1");
        DrawPdfText(content, $"{GpuName} | {VramName}", 52, 564, 9, false, "0.66 0.72 0.80");
        DrawPdfText(content, $"GPU power {GpuPowerWatts:0.0} W | hottest temp {GpuTemperature:0} C | core {GpuCoreClockMhz:0} MHz | memory {GpuMemoryClockMhz:0} MHz", 52, 548, 9, false, "0.66 0.72 0.80");

        DrawPdfSection(content, "Live LLM Telemetry", 38, 506);
        DrawPdfText(content, $"{RequestsPerMinute:0.0} req/min | {OutputTokensPerSecond:0.0} tok/s | TTFT {TimeToFirstTokenMs:0} ms | latency {TotalLatencyMs:0} ms | success {SuccessRate:0.#}%", 52, 480, 11, true, "0.88 0.93 1");
        DrawPdfText(content, LlmSummaryText, 52, 463, 9, false, "0.66 0.72 0.80");
        DrawPdfText(content, $"Derived efficiency: {TokensPerWatt:0.###} tok/W, {MillisecondsPerToken:0.#} ms/token. These are calculated labels, not GPU tensor-core counters.", 52, 447, 9, false, "1.00 0.65 0.20");

        DrawPdfSection(content, "Benchmark History", 38, 405);
        DrawPdfText(content, $"Latest speed {LatestBenchmarkTokensPerSecond:0.0} tok/s | TTFT {LatestBenchmarkTtftMs:0} ms | energy {LatestBenchmarkEnergyWh:0.####} Wh | cost ${LatestBenchmarkCostUsd:0.######}", 52, 379, 11, true, "0.88 0.93 1");
        DrawPdfText(content, BenchmarkSummaryText, 52, 362, 9, false, "0.66 0.72 0.80");

        DrawPdfSection(content, "Metric Honesty", 38, 320);
        DrawPdfText(content, "Tensor-core utilization: unavailable until real NVIDIA/NVML/DCGM counters are integrated.", 52, 294, 10, false, "0.88 0.93 1");
        DrawPdfText(content, "MFLOPS/TOPS-style values: unavailable; ForgeCore does not infer them from utilization, clocks, or power.", 52, 278, 10, false, "0.88 0.93 1");
        DrawPdfText(content, $"Export includes {HardwareSampleLog.Count} recent hardware sample(s), {InferenceSampleLog.Count} LLM telemetry snapshot(s), and {BenchmarkHistorySnapshot.Count} benchmark row(s).", 52, 244, 9, false, "0.45 0.50 0.60");

        var contentBytes = Encoding.ASCII.GetBytes(content.ToString());
        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true);
        var offsets = new List<long>();
        writer.WriteLine("%PDF-1.4");
        offsets.Add(stream.Position); writer.WriteLine("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj");
        offsets.Add(stream.Position); writer.WriteLine("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj");
        offsets.Add(stream.Position); writer.WriteLine("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R /F2 6 0 R >> >> /Contents 5 0 R >> endobj");
        offsets.Add(stream.Position); writer.WriteLine("4 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> endobj");
        offsets.Add(stream.Position); writer.WriteLine($"5 0 obj << /Length {contentBytes.Length} >> stream");
        writer.Flush();
        stream.Write(contentBytes, 0, contentBytes.Length);
        writer.WriteLine();
        writer.WriteLine("endstream endobj");
        offsets.Add(stream.Position); writer.WriteLine("6 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >> endobj");
        var xref = stream.Position;
        writer.WriteLine("xref");
        writer.WriteLine("0 7");
        writer.WriteLine("0000000000 65535 f ");
        foreach (var offset in offsets)
        {
            writer.WriteLine($"{offset:0000000000} 00000 n ");
        }
        writer.WriteLine("trailer << /Size 7 /Root 1 0 R >>");
        writer.WriteLine("startxref");
        writer.WriteLine(xref);
        writer.WriteLine("%%EOF");
        writer.Flush();
        return stream.ToArray();
    }

    private static void DrawPdfSection(StringBuilder content, string title, double x, double y)
    {
        content.AppendLine("0.078 0.095 0.129 rg");
        content.Append(CultureInfo.InvariantCulture, $"{x} {y - 13} 536 32 re f\n");
        content.AppendLine("0.141 0.165 0.212 RG");
        content.Append(CultureInfo.InvariantCulture, $"{x} {y - 13} 536 32 re S\n");
        DrawPdfText(content, title, x + 14, y, 12, true, "0.86 0.91 1");
    }

    private static void DrawPdfText(StringBuilder content, string text, double x, double y, double size, bool bold, string rgb)
    {
        var trimmed = text.Length > 118 ? text[..115] + "..." : text;
        content.Append(rgb).AppendLine(" rg");
        content.AppendLine("BT");
        content.Append(bold ? "/F2 " : "/F1 ").Append(size.ToString("0.#", CultureInfo.InvariantCulture)).AppendLine(" Tf");
        content.Append(x.ToString("0.#", CultureInfo.InvariantCulture)).Append(' ')
            .Append(y.ToString("0.#", CultureInfo.InvariantCulture)).AppendLine(" Td");
        content.Append('(').Append(EscapePdf(trimmed)).AppendLine(") Tj");
        content.AppendLine("ET");
    }

    private static string EscapePdf(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public partial class DashboardSensorPanel : ObservableObject
{
    public DashboardSensorPanel(
        string id,
        string title,
        string subtitle,
        string unit,
        string accentResourceKey,
        ObservableCollection<double> history)
    {
        Id = id;
        Title = title;
        Subtitle = subtitle;
        Unit = unit;
        AccentResourceKey = accentResourceKey;
        History = history;
    }

    public string Id { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Unit { get; }
    public string AccentResourceKey { get; }
    public IBrush AccentBrush => new SolidColorBrush(AccentResourceKey switch
    {
        "MetricCompute" or "AccentCyan" => Color.Parse("#00F0FF"),
        "MetricMemory" or "AccentPurple" => Color.Parse("#D800FF"),
        "MetricThermal" or "AccentYellow" => Color.Parse("#F2B441"),
        "MetricPower" or "AccentOrange" => Color.Parse("#FF8A00"),
        "MetricLlm" or "AccentGreen" => Color.Parse("#00FF66"),
        "MetricError" => Color.Parse("#D44747"),
        "AccentBlue" => Color.Parse("#6E8BFF"),
        _ => Color.Parse("#6E8BFF")
    });
    public IBrush CardBorderBrush => IsSelected
        ? AccentBrush
        : new SolidColorBrush(Color.Parse("#232A36"));
    public Thickness CardBorderThickness => IsSelected ? new(3) : new(1);
    public ObservableCollection<double> History { get; }
    public string GearTip => $"Settings for {Title}: sampling, thresholds, labels, and alert behavior.";
    public string SensorTip => $"Sensor source for {Title}: choose which available motherboard/GPU reading feeds this panel.";
    public string ViewTip => $"View style for {Title}: line graph, shaded graph, progress bar, percent readout, or gauge.";

    [ObservableProperty]
    private double _value;

    [ObservableProperty]
    private string _valueText = "0";

    [ObservableProperty]
    private string _purpose = "";

    [ObservableProperty]
    private string _sensorLine = "";

    [ObservableProperty]
    private string _componentLine = "";

    [ObservableProperty]
    private string _detailLine = "";

    [ObservableProperty]
    private string _hoverDetail = "";

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _viewMode = "line";

    [ObservableProperty]
    private string _sensorSourceOverride = "";

    [ObservableProperty]
    private double _warningThreshold;

    [ObservableProperty]
    private bool _alertsEnabled;

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(CardBorderThickness));
    }

    partial void OnSensorSourceOverrideChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            SensorLine = value.Trim();
        }
    }
}

public sealed partial class LoadedModelStatus : ObservableObject
{
    [ObservableProperty]
    private string _runtimeName = "Detecting runtime";

    [ObservableProperty]
    private string _runtimeState = "Checking";

    [ObservableProperty]
    private string _modelName = "None";

    [ObservableProperty]
    private string _modelState = "Idle";

    [ObservableProperty]
    private string _endpoint = "http://127.0.0.1:5271/v1";

    [ObservableProperty]
    private string _contextLength = "unknown";

    [ObservableProperty]
    private string _memoryText = "RSS unavailable";

    [ObservableProperty]
    private string _lastRequestText = "none yet";

    [ObservableProperty]
    private string _healthText = "Checking";
}

public sealed partial class DashboardChartPanel : ObservableObject
{
    private readonly List<TimeSeriesChartLane> _allLanes;

    public DashboardChartPanel(
        string id,
        string title,
        string summary,
        ObservableCollection<TimeSeriesChartLane> lanes)
    {
        Id = id;
        Title = title;
        Summary = summary;
        _allLanes = lanes.ToList();
        Lanes = new ObservableCollection<TimeSeriesChartLane>(_allLanes);
    }

    public string Id { get; }
    public string Title { get; }
    public string Summary { get; }
    public string DetailText { get; init; } = "";
    public IReadOnlyList<TimeSeriesChartLane> AllLanes => _allLanes;
    public ObservableCollection<TimeSeriesChartLane> Lanes { get; }
    public string GearTip => $"Chart settings for {Title}: time labels, visible lanes, and display emphasis.";
    public string SensorTip => $"Choose which lanes feed {Title}. Mixed units stay separated instead of sharing one fake axis.";
    public string ViewTip => $"View mode for {Title}: stacked lanes, all lanes, or primary lane only.";
    public string ExpandTip => $"Open {Title} in a larger chart window.";
    public string LaneSummary => string.Join(", ", Lanes.Select(lane => $"{lane.Label} ({lane.Unit})"));

    [ObservableProperty]
    private bool _showChronologicalTime = true;

    [ObservableProperty]
    private string _viewMode = "stacked lanes";

    public void ApplyVisibleLanes(IEnumerable<string> labels)
    {
        var selected = labels
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0)
        {
            selected = _allLanes.Select(lane => lane.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        Lanes.Clear();
        foreach (var lane in _allLanes.Where(lane => selected.Contains(lane.Label)))
        {
            Lanes.Add(lane);
        }

        OnPropertyChanged(nameof(LaneSummary));
    }

    public void ApplyViewMode(string viewMode)
    {
        ViewMode = string.IsNullOrWhiteSpace(viewMode) ? "stacked lanes" : viewMode;
        if (ViewMode.Equals("primary lane only", StringComparison.OrdinalIgnoreCase))
        {
            ApplyVisibleLanes(new[] { _allLanes.First().Label });
            return;
        }

        if (Lanes.Count == 0 || ViewMode.Equals("all lanes", StringComparison.OrdinalIgnoreCase))
        {
            ApplyVisibleLanes(_allLanes.Select(lane => lane.Label));
        }
    }
}

public sealed class DashboardProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Version { get; set; }
    public List<DashboardPanelDefinition> Panels { get; set; } = new();
    public List<DashboardChartWidget> ChartWidgets { get; set; } = new();
    public List<DashboardLayoutItem> LayoutItems { get; set; } = new();
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class DashboardPanelDefinition
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string MetricKey { get; set; } = "";
    public string Unit { get; set; } = "";
    public string PanelKind { get; set; } = "";
    public string ViewMode { get; set; } = "";
    public string SensorSource { get; set; } = "";
    public int GridColumn { get; set; }
    public int GridRow { get; set; }
    public int ColumnSpan { get; set; }
    public int RowSpan { get; set; }
}

public sealed class DashboardChartWidget
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Mode { get; set; } = "";
    public int GridColumn { get; set; }
    public int GridRow { get; set; }
    public int ColumnSpan { get; set; }
    public int RowSpan { get; set; }
    public List<string> Metrics { get; set; } = new();
}

public sealed class DashboardLayoutItem
{
    public string Id { get; set; } = "";
    public int GridColumn { get; set; }
    public int GridRow { get; set; }
    public int ColumnSpan { get; set; }
    public int RowSpan { get; set; }
}

public sealed class InferenceTelemetrySnapshot
{
    public int ActiveRequests { get; set; }
    public double RequestsPerMinute { get; set; }
    public double SuccessRate { get; set; }
    public double ErrorRate { get; set; }
    public double AverageTimeToFirstTokenMs { get; set; }
    public double AverageLatencyMs { get; set; }
    public double OutputTokensPerSecond { get; set; }
    public double PromptTokens { get; set; }
    public double CompletionTokens { get; set; }
    public double TotalTokens { get; set; }
    public bool LastStreaming { get; set; }
    public string LastModel { get; set; } = "";
    public string LastRuntime { get; set; } = "";
    public DateTimeOffset? LastRequestUtc { get; set; }
    public double EstimatedCostUsd { get; set; }
}
