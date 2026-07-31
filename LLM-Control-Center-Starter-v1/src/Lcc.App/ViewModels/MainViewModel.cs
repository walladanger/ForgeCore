using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.Contracts;
using Lcc.Telemetry;
using Lcc.Runtime.Ollama;
using Lcc.Agent.Codex;

namespace Lcc.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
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
    private string _codexStatus = "Checking...";

    public MainViewModel(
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

        // Subscribe to incoming telemetry samples
        _samplingService.SamplesReceived += OnSamplesReceived;

        // Run async hardware and discovery polling tasks
        Task.Run(InitializeHardwareInfoAsync);
        Task.Run(StartDiscoveryPollingLoop);
    }

    private void OnSamplesReceived(IEnumerable<MetricSample> samples)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            foreach (var sample in samples)
            {
                switch (sample.MetricKey)
                {
                    case "cpu_utilization":
                        CpuUtilization = sample.Value;
                        break;
                    case "ram_utilization":
                        RamUtilization = sample.Value;
                        break;
                    case "gpu_utilization":
                        GpuUtilization = sample.Value;
                        break;
                    case "vram_utilization":
                        VramUtilization = sample.Value;
                        break;
                }
            }
        });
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

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                OllamaStatus = ollamaOnline ? "Online" : "Offline";
                OllamaLoadedModel = ollamaOnline 
                    ? (loadedModels.Any() ? string.Join(", ", loadedModels) : "None (Idle)") 
                    : "N/A";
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

    ~MainViewModel()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
