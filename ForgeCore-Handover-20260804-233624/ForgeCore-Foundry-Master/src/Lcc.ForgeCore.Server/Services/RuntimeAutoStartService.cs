namespace ForgeCore.Server.Services;

public sealed class RuntimeAutoStartService : BackgroundService
{
    private readonly ForgeCoreConfigStore _configStore;
    private readonly RuntimeSupervisor _supervisor;
    private readonly ILogger<RuntimeAutoStartService> _logger;

    public RuntimeAutoStartService(
        ForgeCoreConfigStore configStore,
        RuntimeSupervisor supervisor,
        ILogger<RuntimeAutoStartService> logger)
    {
        _configStore = configStore;
        _supervisor = supervisor;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var runtime in _configStore.Snapshot().Runtimes.Where(item => item.Enabled && item.AutoStart))
        {
            var result = await _supervisor.StartAsync(runtime, stoppingToken);
            _logger.LogInformation("Autostart {RuntimeId}: {Message}", runtime.Id, result.Message);
        }
    }
}
