using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Lcc.App.ViewModels;
using Lcc.App.Views;
using Lcc.Contracts;
using Lcc.Infrastructure;
using Lcc.Telemetry;
using Lcc.Platform.Windows;
using Lcc.Gpu.Nvidia;
using Lcc.Runtime.Ollama;
using Lcc.Agent.Codex;

namespace Lcc.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private TelemetrySamplingService? _samplingService;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection();

            services.AddLogging(builder =>
            {
                builder.AddConsole();
                builder.AddDebug();
            });

            var dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lcc.db");
            services.AddSingleton(new DatabaseManager(dbPath));

            // Platform specific registrations
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                services.AddSingleton<ITelemetryProvider, WindowsTelemetryProvider>();
                services.AddSingleton<IHardwareInventoryProvider, WindowsHardwareInventoryProvider>();
            }

            // Nvidia telemetry provider (fails soft if nvidia-smi is missing)
            services.AddSingleton<ITelemetryProvider, NvidiaTelemetryProvider>();
            services.AddSingleton<IHardwareInventoryProvider, NvidiaHardwareInventoryProvider>();

            // Runtime and Agent adapters
            services.AddSingleton<OllamaRuntimeAdapter>();
            services.AddSingleton<CodexAgentAdapter>();

            services.AddSingleton<TelemetrySamplingService>();
            services.AddSingleton<MainViewModel>();

            _serviceProvider = services.BuildServiceProvider();

            // Initialize database
            var dbManager = _serviceProvider.GetRequiredService<DatabaseManager>();
            try
            {
                dbManager.InitializeAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Database initialization failed: {ex.Message}");
            }

            // Start telemetry sampling
            _samplingService = _serviceProvider.GetRequiredService<TelemetrySamplingService>();
            _samplingService.Start();

            var viewModel = _serviceProvider.GetRequiredService<MainViewModel>();
            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };

            desktop.Exit += async (sender, args) =>
            {
                if (_samplingService != null)
                {
                    await _samplingService.StopAsync();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}