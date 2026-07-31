using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.Contracts;
using Lcc.Telemetry;
using Lcc.Runtime.Ollama;
using Lcc.Agent.Codex;

namespace Lcc.App.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private const int MaxHistoryPoints = 90;

    private readonly TelemetrySamplingService _samplingService;
    private readonly OllamaRuntimeAdapter _ollamaAdapter;
    private readonly CodexAgentAdapter _codexAdapter;
    private readonly IEnumerable<IHardwareInventoryProvider> _inventoryProviders;
    private readonly CancellationTokenSource _cts = new();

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

    public ObservableCollection<double> CpuHistory { get; } = new();
    public ObservableCollection<double> GpuHistory { get; } = new();
    public ObservableCollection<double> VramHistory { get; } = new();
    public ObservableCollection<double> PowerHistory { get; } = new();

    public DashboardViewModel(
        TelemetrySamplingService samplingService,
        OllamaRuntimeAdapter ollamaAdapter,
        CodexAgentAdapter codexAdapter,
        IEnumerable<IHardwareInventoryProvider> inventoryProviders)
    {
        _samplingService = samplingService;
        _ollamaAdapter = ollamaAdapter;
        _codexAdapter = codexAdapter;
        _inventoryProviders = inventoryProviders;

        _isSampling = _samplingService.IsRunning;
        _statusText = _isSampling ? "Sampling Active" : "Sampling Paused";
        _buttonText = _isSampling ? "Pause Diagnostics" : "Resume Diagnostics";

        _samplingService.SamplesReceived += OnSamplesReceived;

        Task.Run(InitializeHardwareInfoAsync);
        Task.Run(StartDiscoveryPollingLoop);
    }

    private void OnSamplesReceived(IEnumerable<MetricSample> samples)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var list = samples.ToList();
            double? cpu = null, ram = null, gpu = null, vram = null, temp = null, power = null, coreClock = null, memClock = null, vramUsed = null;

            foreach (var sample in list)
            {
                switch (sample.MetricKey)
                {
                    case "cpu_utilization": cpu = sample.Value; break;
                    case "ram_utilization": ram = sample.Value; break;
                    case "gpu_utilization": gpu = sample.Value; break;
                    case "vram_utilization": vram = sample.Value; break;
                    case "vram_used_mib": vramUsed = sample.Value; break;
                    case "gpu_temperature": temp = sample.Value; break;
                    case "gpu_power_watts": power = sample.Value; break;
                    case "gpu_core_clock_mhz": coreClock = sample.Value; break;
                    case "gpu_memory_clock_mhz": memClock = sample.Value; break;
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
            if (gpu.HasValue) PushHistory(GpuHistory, gpu.Value);
            if (vram.HasValue) PushHistory(VramHistory, vram.Value);
            if (power.HasValue) PushHistory(PowerHistory, power.Value);
        });
    }

    private static void PushHistory(ObservableCollection<double> history, double value)
    {
        history.Add(value);
        while (history.Count > MaxHistoryPoints) history.RemoveAt(0);
    }

    public void UpdateVramText(double usedMiB, double totalMiB)
    {
        VramUsedMiB = usedMiB;
        VramTotalMiB = totalMiB;
        VramUsedText = $"{Math.Round(usedMiB)} MiB / {Math.Round(totalMiB)} MiB";
    }

    private async Task InitializeHardwareInfoAsync()
    {
        foreach (var provider in _inventoryProviders)
        {
            try
            {
                var devices = await provider.GetDevicesAsync(CancellationToken.None);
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
                    else if (device.DeviceType == "GPU")
                    {
                        GpuName = device.Identity.Name;
                        VramName = $"Dedicated VRAM ({Math.Round((double)device.TotalMemoryBytes / (1024 * 1024 * 1024), 0)} GB)";
                        UpdateVramText(0, device.TotalMemoryBytes / (1024.0 * 1024.0));
                    }
                }
            }
            catch
            {
                // Soft fail on inventory errors
            }
        }
    }

    private async Task StartDiscoveryPollingLoop()
    {
        while (!_cts.Token.IsCancellationRequested)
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
                    catch
                    {
                        // Process may have exited between check and lookup.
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
            });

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

    public void Dispose()
    {
        _samplingService.SamplesReceived -= OnSamplesReceived;
        _cts.Cancel();
        _cts.Dispose();
    }
}
