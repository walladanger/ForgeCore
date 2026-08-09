using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using Lcc.App.Diagnostics;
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

            AppDiagnostics.Configure(_serviceProvider.GetRequiredService<ILoggerFactory>());
            var logger = AppDiagnostics.CreateLogger<App>();
            RegisterGlobalExceptionHandlers(logger);

            // Storage is initialized before any view model starts polling it, otherwise the
            // dashboard queries tables that do not exist yet.
            var dataStore = _serviceProvider.GetRequiredService<IAppDataStore>();
            var dbManager = _serviceProvider.GetRequiredService<DatabaseManager>();
            var storageFailure = InitializeStorage(logger, dataStore, dbManager);

            // Sampling starts before the view models are built: the dashboard snapshots
            // TelemetrySamplingService.IsRunning in its constructor.
            _samplingService = _serviceProvider.GetRequiredService<TelemetrySamplingService>();
            _samplingService.Start();

            _mainViewModel = _serviceProvider.GetRequiredService<MainViewModel>();
            if (storageFailure != null)
            {
                _mainViewModel.StartupErrorText = storageFailure;
                _mainViewModel.Dashboard.DashboardStatusText = storageFailure;
            }

            AppDiagnostics.Observe(_mainViewModel.InitializeAsync(), nameof(App), "View model initialization");

            desktop.MainWindow = new MainWindow
            {
                DataContext = _mainViewModel,
            };

            desktop.Exit += async (sender, args) =>
            {
                // This handler is async void: a fault here would otherwise crash the process on exit.
                try
                {
                    if (_samplingService != null)
                    {
                        await _samplingService.StopAsync();
                    }
                    _mainViewModel?.Dashboard.Dispose();
                    _mainViewModel?.Benchmarks.Dispose();
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Shutdown cleanup failed.");
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void RegisterGlobalExceptionHandlers(ILogger logger)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                logger.LogCritical(exception, "Unhandled exception (terminating: {IsTerminating}).", args.IsTerminating);
            }
            else
            {
                logger.LogCritical("Unhandled non-exception fault (terminating: {IsTerminating}).", args.IsTerminating);
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            logger.LogError(args.Exception, "Unobserved background task exception.");
            args.SetObserved();
        };
    }

    /// <summary>
    /// Initializes both storage layers and returns a user-facing message when either fails,
    /// so a broken database surfaces in the UI instead of only failing later reads and writes.
    /// </summary>
    private static string? InitializeStorage(ILogger logger, IAppDataStore dataStore, DatabaseManager databaseManager)
    {
        try
        {
            dataStore.InitializeAsync().GetAwaiter().GetResult();
            databaseManager.InitializeAsync().GetAwaiter().GetResult();
            return null;
        }
        catch (Exception exception)
        {
            logger.LogCritical(exception, "Database initialization failed; history and audit features are unavailable.");
            return $"Database initialization failed: {exception.Message}. History and audit features are unavailable.";
        }
    }
}
