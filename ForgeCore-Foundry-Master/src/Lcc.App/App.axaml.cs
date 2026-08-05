using System;
using System.IO;
using System.Net.Http;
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
using Lcc.Agent.OpenCode;
using Lcc.Configuration;
using Lcc.Benchmarks;

namespace Lcc.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private TelemetrySamplingService? _samplingService;
    private MainViewModel? _mainViewModel;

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
            services.AddSingleton<IAppDataStore>(new AppDataStore(dbPath));
            services.AddSingleton<AppDataStore>();
            services.AddSingleton<DatabaseManager>(new DatabaseManager(dbPath));

            // HTTP clients
            services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(120) });

            // Platform specific registrations
            services.AddSingleton<IProcessEnvironmentReader, WindowsProcessEnvironmentReader>();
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
            services.AddSingleton<OpenCodeAgentAdapter>();

            // ForgeCore-owned configuration surface with optional backend adapters behind it.
            services.AddSingleton<ForgeCoreServerConfigurationHandler>();
            services.AddSingleton<IConfigurationTransactionHandler>(sp => sp.GetRequiredService<ForgeCoreServerConfigurationHandler>());
            services.AddSingleton<ConfigurationTransactionService>();
            services.AddSingleton<AuditLogService>();
            services.AddSingleton<IAuditLog>(sp => sp.GetRequiredService<AuditLogService>());
            services.AddSingleton<ProfileService>();

            // Phase 3: Benchmarks and power
            services.AddSingleton<NvidiaPowerMeter>();
            services.AddSingleton<ForgeCoreOpenAiBenchmarkRunner>();
            services.AddSingleton<IBenchmarkRunner>(sp => sp.GetRequiredService<ForgeCoreOpenAiBenchmarkRunner>());
            services.AddSingleton<IBenchmarkDefinitionCatalog, BenchmarkDefinitionCatalog>();
            services.AddSingleton<BenchmarkService>();
            services.AddSingleton<ElectricityRateService>();
            services.AddSingleton<BenchmarkComparisonService>();

            // Telemetry + view models
            services.AddSingleton<TelemetrySamplingService>();
            services.AddSingleton<DashboardViewModel>();
            services.AddSingleton<ConfigurationViewModel>();
            services.AddSingleton<BenchmarksViewModel>();
            services.AddSingleton<MainViewModel>();

            _serviceProvider = services.BuildServiceProvider();

            // Initialize database
            var dataStore = _serviceProvider.GetRequiredService<IAppDataStore>();
            try
            {
                dataStore.InitializeAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Database initialization failed: {ex.Message}");
            }

            // Start telemetry sampling
            _samplingService = _serviceProvider.GetRequiredService<TelemetrySamplingService>();
            _samplingService.Start();

            _mainViewModel = _serviceProvider.GetRequiredService<MainViewModel>();
            // Ensure database tables are created before telemetry sampling starts
            var dbManager = _serviceProvider.GetRequiredService<DatabaseManager>();
            dbManager.InitializeAsync().GetAwaiter().GetResult();
            _mainViewModel.InitializeAsync().ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    Console.WriteLine($"ViewModel initialization failed: {t.Exception?.GetBaseException().Message}");
                }
            });

            desktop.MainWindow = new MainWindow
            {
                DataContext = _mainViewModel,
            };

            desktop.Exit += async (sender, args) =>
            {
                if (_samplingService != null)
                {
                    await _samplingService.StopAsync();
                }
                _mainViewModel?.Dashboard.Dispose();
                _mainViewModel?.Benchmarks.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
