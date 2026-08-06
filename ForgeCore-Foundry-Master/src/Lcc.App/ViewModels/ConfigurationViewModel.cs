using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lcc.Agent.Codex;
using Lcc.Agent.OpenCode;
using Lcc.Contracts;
using Lcc.Configuration;

namespace Lcc.App.ViewModels;

public partial class SettingItemViewModel : ViewModelBase
{
    private readonly ForgeCoreServerConfigurationHandler _handler;

    public string Key { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public bool RequiresRestart { get; }
    public SettingValueType ValueType { get; }

    [ObservableProperty]
    private string _currentValue;

    [ObservableProperty]
    private string _requestedValue;

    [ObservableProperty]
    private string _stateText = "Unknown";

    [ObservableProperty]
    private string _stateColor = "#576070";

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _isDirty;

    public SettingItemViewModel(ConfigurationSettingDescriptor descriptor, ForgeCoreServerConfigurationHandler handler)
    {
        _handler = handler;
        Key = descriptor.Key;
        DisplayName = descriptor.DisplayName;
        Description = descriptor.Description;
        RequiresRestart = descriptor.RequiresRestart;
        ValueType = descriptor.ValueType;
        CurrentValue = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(descriptor.Key);
        RequestedValue = CurrentValue;
    }

    partial void OnRequestedValueChanged(string value)
    {
        IsDirty = value != CurrentValue;
    }

    public void RefreshCurrent()
    {
        CurrentValue = ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(Key);
        RequestedValue = CurrentValue;
        IsDirty = false;
        StateText = "Unknown";
        Message = string.Empty;
        StateColor = "#576070";
    }

    public void SetState(ConfigurationChangeState state, string message)
    {
        StateText = state.ToString();
        Message = message;
        StateColor = state switch
        {
            ConfigurationChangeState.Verified => "#3DD6A8",
            ConfigurationChangeState.RolledBack => "#F2B441",
            ConfigurationChangeState.Failed => "#FF5D6B",
            ConfigurationChangeState.Unsupported => "#576070",
            ConfigurationChangeState.Saved => "#6E8BFF",
            _ => "#576070"
        };
    }
}

public sealed class ServerRuntimeDefinition
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Type { get; set; } = "openai-compatible";
    public string BaseUrl { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool AutoStart { get; set; }
    public string ExecutablePath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string HealthPath { get; set; } = "/models";
    public string Notes { get; set; } = string.Empty;
}

public sealed class ServerRuntimeStatus
{
    public ServerRuntimeDefinition Runtime { get; set; } = new();
    public bool IsActive { get; set; }
    public bool IsReachable { get; set; }
    public bool IsManagedProcessRunning { get; set; }
    public int? ProcessId { get; set; }
    public string Status { get; set; } = string.Empty;
}

public partial class ServerRuntimeEditorViewModel : ObservableObject
{
    public ServerRuntimeEditorViewModel(ServerRuntimeStatus status)
    {
        Runtime = status.Runtime;
        IsActive = status.IsActive;
        IsReachable = status.IsReachable;
        IsManagedProcessRunning = status.IsManagedProcessRunning;
        ProcessId = status.ProcessId;
        Status = status.Status;
    }

    public ServerRuntimeDefinition Runtime { get; }
    public string Id => Runtime.Id;
    public string DisplayName => Runtime.DisplayName;
    public string Type => Runtime.Type;
    public string BaseUrl => Runtime.BaseUrl;
    public string HealthPath => Runtime.HealthPath;
    public string ExecutablePath => string.IsNullOrWhiteSpace(Runtime.ExecutablePath) ? "External / not configured" : Runtime.ExecutablePath;
    public string ActiveText => IsActive ? "ACTIVE" : "AVAILABLE";
    public string ReachabilityText => IsReachable ? "Reachable" : IsManagedProcessRunning ? "Starting" : "Offline";
    public string StatusBrush => IsReachable ? "#3DD6A8" : IsManagedProcessRunning ? "#F2B441" : "#FF8A00";
    public string ActiveBrush => IsActive ? "#6E8BFF" : "#718096";
    public string ProcessText => ProcessId.HasValue ? $"PID {ProcessId.Value}" : "No managed process";

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _isReachable;

    [ObservableProperty]
    private bool _isManagedProcessRunning;

    [ObservableProperty]
    private int? _processId;

    [ObservableProperty]
    private string _status = string.Empty;

    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ActiveText));
        OnPropertyChanged(nameof(ActiveBrush));
    }

    partial void OnIsReachableChanged(bool value)
    {
        OnPropertyChanged(nameof(ReachabilityText));
        OnPropertyChanged(nameof(StatusBrush));
    }

    partial void OnIsManagedProcessRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(ReachabilityText));
        OnPropertyChanged(nameof(StatusBrush));
    }

    partial void OnProcessIdChanged(int? value)
    {
        OnPropertyChanged(nameof(ProcessText));
    }
}

public partial class ConfigurationViewModel : ViewModelBase
{
    private static readonly JsonSerializerOptions RuntimeJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly ForgeCoreServerConfigurationHandler _handler;
    private readonly ConfigurationTransactionService _transactionService;
    private readonly AuditLogService _auditLog;
    private readonly ProfileService _profileService;
    private readonly HttpClient _httpClient;
    private readonly CodexAgentAdapter _codexAdapter;
    private readonly OpenCodeAgentAdapter _openCodeAdapter;

    public ObservableCollection<SettingItemViewModel> Settings { get; } = new();
    public ObservableCollection<RuntimeEndpointDescriptor> Runtimes { get; } = new();
    public ObservableCollection<RuntimeStatusItemViewModel> RuntimeStatuses { get; } = new();
    public ObservableCollection<ServerRuntimeEditorViewModel> ServerRuntimeStatuses { get; } = new();
    public ObservableCollection<AgentIntegrationItemViewModel> AgentIntegrations { get; } = new();
    public ObservableCollection<ConfigurationTransaction> Transactions { get; } = new();
    public ObservableCollection<AuditLogEntry> AuditEntries { get; } = new();
    public ObservableCollection<ProfileDefinition> Profiles { get; } = new();

    [ObservableProperty]
    private string _statusText = "Ready";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private ProfileDefinition? _selectedProfile;

    [ObservableProperty]
    private ConfigurationTransaction? _selectedTransaction;

    [ObservableProperty]
    private string _newProfileName = string.Empty;

    [ObservableProperty]
    private string _newProfileDescription = string.Empty;

    [ObservableProperty]
    private string _newProfileModel = string.Empty;

    [ObservableProperty]
    private ServerRuntimeEditorViewModel? _selectedServerRuntime;

    [ObservableProperty]
    private string _serverStatusText = "Server runtime editor is ready.";

    [ObservableProperty]
    private string _editedRuntimeId = string.Empty;

    [ObservableProperty]
    private string _editedRuntimeDisplayName = string.Empty;

    [ObservableProperty]
    private string _editedRuntimeType = "openai-compatible";

    [ObservableProperty]
    private string _editedRuntimeBaseUrl = "http://127.0.0.1:8080/v1";

    [ObservableProperty]
    private string _editedRuntimeExecutablePath = @"runtimes\llama.cpp\llama-server.exe";

    [ObservableProperty]
    private string _editedRuntimeArguments = @"--model models\your-model.gguf --host 127.0.0.1 --port 8080";

    [ObservableProperty]
    private string _editedRuntimeHealthPath = "/models";

    [ObservableProperty]
    private string _editedRuntimeWorkingDirectory = string.Empty;

    [ObservableProperty]
    private string _editedRuntimeNotes = "Default backend. Put llama-server.exe in runtimes/llama.cpp and a GGUF model in models.";

    [ObservableProperty]
    private bool _editedRuntimeEnabled = true;

    [ObservableProperty]
    private bool _editedRuntimeAutoStart;

    public ConfigurationViewModel(
        ForgeCoreServerConfigurationHandler handler,
        ConfigurationTransactionService transactionService,
        AuditLogService auditLog,
        ProfileService profileService,
        HttpClient httpClient,
        CodexAgentAdapter codexAdapter,
        OpenCodeAgentAdapter openCodeAdapter)
    {
        _handler = handler;
        _transactionService = transactionService;
        _auditLog = auditLog;
        _profileService = profileService;
        _httpClient = httpClient;
        _codexAdapter = codexAdapter;
        _openCodeAdapter = openCodeAdapter;
    }

    public async Task InitializeAsync()
    {
        var descriptors = await _handler.GetSupportedSettingsAsync(default);
        Settings.Clear();
        foreach (var descriptor in descriptors)
        {
            Settings.Add(new SettingItemViewModel(descriptor, _handler));
        }
        Runtimes.Clear();
        foreach (var runtime in _handler.GetRuntimeInventory())
        {
            Runtimes.Add(runtime);
        }
        await ReloadRuntimeStatusesAsync();
        await ReloadServerRuntimesAsync();
        ReloadAgentIntegrations();
        await ReloadHistoryAsync();
        await ReloadProfilesAsync();
    }

    private async Task ReloadRuntimeStatusesAsync()
    {
        RuntimeStatuses.Clear();
        var selected = _handler.GetSelectedRuntime();
        foreach (var runtime in _handler.GetRuntimeInventory())
        {
            var status = await ProbeRuntimeAsync(runtime);
            RuntimeStatuses.Add(new RuntimeStatusItemViewModel(runtime)
            {
                IsSelected = selected != null && string.Equals(selected.Id, runtime.Id, StringComparison.OrdinalIgnoreCase),
                IsHealthy = status.Healthy,
                HealthText = status.Healthy ? "Reachable" : "Unavailable",
                DetailText = status.Detail
            });
        }
    }

    private void ReloadAgentIntegrations()
    {
        AgentIntegrations.Clear();
        AgentIntegrations.Add(new AgentIntegrationItemViewModel(
            "Codex",
            _codexAdapter.IsInstalled(),
            "Codex desktop/local workspace integration",
            "Use ForgeCore's /v1 endpoint as the shared local model route for coding-agent work."));
        AgentIntegrations.Add(new AgentIntegrationItemViewModel(
            "OpenCode",
            _openCodeAdapter.IsInstalled(),
            "OpenCode CLI/workspace integration",
            "Point OpenCode-compatible tooling at ForgeCore Server when you want the same runtime and telemetry surface."));
    }

    private async Task<(bool Healthy, string Detail)> ProbeRuntimeAsync(RuntimeEndpointDescriptor runtime)
    {
        try
        {
            var url = runtime.RuntimeType == "ollama"
                ? runtime.BaseUrl.TrimEnd('/') + "/api/tags"
                : runtime.BaseUrl.TrimEnd('/') + "/models";
            using var response = await _httpClient.GetAsync(url);
            return response.IsSuccessStatusCode
                ? (true, $"{runtime.DisplayName} answered {(int)response.StatusCode} at {url}")
                : (false, $"{runtime.DisplayName} returned {(int)response.StatusCode} at {url}");
        }
        catch (Exception ex)
        {
            return (false, $"{runtime.DisplayName} did not answer: {ex.Message}");
        }
    }

    private async Task ReloadHistoryAsync()
    {
        var transactions = await _transactionService.GetRecentTransactionsAsync(50);
        Transactions.Clear();
        foreach (var transaction in transactions)
        {
            Transactions.Add(transaction);
        }

        var auditEntries = await _auditLog.GetRecentAsync(100);
        AuditEntries.Clear();
        foreach (var entry in auditEntries)
        {
            AuditEntries.Add(entry);
        }
    }

    private string ControlPlaneUrl => (Settings.FirstOrDefault(setting =>
            setting.Key == ForgeCoreServerConfigurationHandler.SettingApiBaseUrl)?.RequestedValue
        ?? ForgeCoreServerConfigurationHandler.GetCurrentEffectiveValue(ForgeCoreServerConfigurationHandler.SettingApiBaseUrl)
        ?? "http://127.0.0.1:5271").TrimEnd('/');

    private async Task ReloadServerRuntimesAsync()
    {
        try
        {
            using var response = await _httpClient.GetAsync($"{ControlPlaneUrl}/api/runtimes");
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadAsStringAsync();
            var statuses = JsonSerializer.Deserialize<ServerRuntimeStatus[]>(payload, RuntimeJsonOptions) ?? [];
            var previousId = SelectedServerRuntime?.Id;

            ServerRuntimeStatuses.Clear();
            foreach (var status in statuses)
            {
                ServerRuntimeStatuses.Add(new ServerRuntimeEditorViewModel(status));
            }

            SelectedServerRuntime = ServerRuntimeStatuses.FirstOrDefault(runtime =>
                    string.Equals(runtime.Id, previousId, StringComparison.OrdinalIgnoreCase))
                ?? ServerRuntimeStatuses.FirstOrDefault(runtime => runtime.IsActive)
                ?? ServerRuntimeStatuses.FirstOrDefault();

            ServerStatusText = ServerRuntimeStatuses.Count == 0
                ? "ForgeCore Server answered, but no runtimes were returned."
                : $"Loaded {ServerRuntimeStatuses.Count} server runtime(s) from {ControlPlaneUrl}.";
        }
        catch (Exception ex)
        {
            ServerRuntimeStatuses.Clear();
            ServerStatusText = $"ForgeCore Server is not reachable at {ControlPlaneUrl}: {ex.Message}";
        }
    }

    partial void OnSelectedServerRuntimeChanged(ServerRuntimeEditorViewModel? value)
    {
        if (value == null)
        {
            return;
        }

        LoadRuntimeIntoEditor(value.Runtime);
    }

    private void LoadRuntimeIntoEditor(ServerRuntimeDefinition runtime)
    {
        EditedRuntimeId = runtime.Id;
        EditedRuntimeDisplayName = runtime.DisplayName;
        EditedRuntimeType = string.IsNullOrWhiteSpace(runtime.Type) ? "openai-compatible" : runtime.Type;
        EditedRuntimeBaseUrl = runtime.BaseUrl;
        EditedRuntimeExecutablePath = runtime.ExecutablePath;
        EditedRuntimeArguments = runtime.Arguments;
        EditedRuntimeHealthPath = string.IsNullOrWhiteSpace(runtime.HealthPath) ? "/models" : runtime.HealthPath;
        EditedRuntimeWorkingDirectory = runtime.WorkingDirectory;
        EditedRuntimeNotes = runtime.Notes;
        EditedRuntimeEnabled = runtime.Enabled;
        EditedRuntimeAutoStart = runtime.AutoStart;
    }

    private ServerRuntimeDefinition BuildEditedRuntime() => new()
    {
        Id = EditedRuntimeId.Trim(),
        DisplayName = EditedRuntimeDisplayName.Trim(),
        Type = string.IsNullOrWhiteSpace(EditedRuntimeType) ? "openai-compatible" : EditedRuntimeType.Trim(),
        BaseUrl = EditedRuntimeBaseUrl.Trim(),
        Enabled = EditedRuntimeEnabled,
        AutoStart = EditedRuntimeAutoStart,
        ExecutablePath = EditedRuntimeExecutablePath.Trim(),
        Arguments = EditedRuntimeArguments.Trim(),
        WorkingDirectory = EditedRuntimeWorkingDirectory.Trim(),
        HealthPath = string.IsNullOrWhiteSpace(EditedRuntimeHealthPath) ? "/models" : EditedRuntimeHealthPath.Trim(),
        Notes = EditedRuntimeNotes.Trim()
    };

    [RelayCommand]
    private async Task RefreshServerRuntimesAsync()
    {
        await ReloadServerRuntimesAsync();
    }

    [RelayCommand]
    private async Task SaveServerRuntimeAsync()
    {
        if (string.IsNullOrWhiteSpace(EditedRuntimeId))
        {
            ServerStatusText = "Select a runtime before saving.";
            return;
        }

        if (!Uri.TryCreate(EditedRuntimeBaseUrl, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not ("http" or "https"))
        {
            ServerStatusText = "Base URL must be an absolute http or https URL, usually http://127.0.0.1:8080/v1.";
            return;
        }

        var runtime = BuildEditedRuntime();
        IsBusy = true;
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(runtime, RuntimeJsonOptions), Encoding.UTF8, "application/json");
            using var response = await _httpClient.PutAsync($"{ControlPlaneUrl}/api/runtimes/{Uri.EscapeDataString(runtime.Id)}", content);
            response.EnsureSuccessStatusCode();
            ServerStatusText = $"{runtime.DisplayName} saved. Use Start, Select, or Refresh to verify the live state.";
            await ReloadServerRuntimesAsync();
        }
        catch (Exception ex)
        {
            ServerStatusText = $"Save failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SelectServerRuntimeAsync()
    {
        await RunServerRuntimeActionAsync("select", "selected");
    }

    [RelayCommand]
    private async Task StartServerRuntimeAsync()
    {
        await RunServerRuntimeActionAsync("start", "started");
    }

    [RelayCommand]
    private async Task StopServerRuntimeAsync()
    {
        await RunServerRuntimeActionAsync("stop", "stopped");
    }

    private async Task RunServerRuntimeActionAsync(string action, string resultLabel)
    {
        if (string.IsNullOrWhiteSpace(EditedRuntimeId))
        {
            ServerStatusText = "Select a runtime first.";
            return;
        }

        IsBusy = true;
        try
        {
            using var response = await _httpClient.PostAsync(
                $"{ControlPlaneUrl}/api/runtimes/{Uri.EscapeDataString(EditedRuntimeId)}/{action}",
                content: null);
            response.EnsureSuccessStatusCode();
            ServerStatusText = $"{EditedRuntimeDisplayName} {resultLabel}.";
            await ReloadServerRuntimesAsync();
        }
        catch (Exception ex)
        {
            ServerStatusText = $"{action} failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ReloadProfilesAsync()
    {
        var profiles = await _profileService.GetProfilesAsync();
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }
        SelectedProfile = Profiles.FirstOrDefault(p => p.IsActive) ?? Profiles.FirstOrDefault();
    }

    [RelayCommand]
    private async Task RollbackTransactionAsync()
    {
        if (SelectedTransaction == null)
        {
            StatusText = "Select a committed transaction to roll back.";
            return;
        }

        if (SelectedTransaction.Status != ConfigurationTransactionStatus.Committed)
        {
            StatusText = "Only committed transactions can be rolled back.";
            return;
        }

        IsBusy = true;
        StatusText = "Running rollback transaction...";
        try
        {
            var rollback = await _transactionService.RollbackCommittedAsync(SelectedTransaction);
            Transactions.Insert(0, rollback);
            await ReloadHistoryAsync();

            foreach (var setting in Settings)
            {
                var report = rollback.Reports.LastOrDefault(r => r.SettingKey == setting.Key);
                if (report != null)
                {
                    setting.SetState(report.State, report.Message);
                    setting.CurrentValue = report.EffectiveValue ?? report.SavedValue ?? setting.CurrentValue;
                }
            }

            StatusText = $"Rollback {rollback.Status}: previous values re-applied.";
        }
        catch (Exception ex)
        {
            StatusText = $"Rollback failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await InitializeAsync();
        StatusText = "Refreshed from runtime.";
    }

    [RelayCommand]
    private async Task ValidateRuntimeAsync(RuntimeStatusItemViewModel? runtimeStatus)
    {
        if (runtimeStatus == null)
        {
            StatusText = "Select a runtime row first.";
            return;
        }

        IsBusy = true;
        try
        {
            var health = await ProbeRuntimeAsync(runtimeStatus.Runtime);
            runtimeStatus.IsHealthy = health.Healthy;
            runtimeStatus.HealthText = health.Healthy ? "Reachable" : "Unavailable";
            runtimeStatus.DetailText = health.Detail;

            if (!health.Healthy)
            {
                StatusText = $"Runtime switch blocked: {runtimeStatus.Runtime.DisplayName} is not reachable.";
                return;
            }

            foreach (var setting in Settings)
            {
                if (setting.Key == ForgeCoreServerConfigurationHandler.SettingRuntimeType)
                {
                    setting.RequestedValue = runtimeStatus.Runtime.Id;
                }
                if (setting.Key == ForgeCoreServerConfigurationHandler.SettingRuntimeEndpoint)
                {
                    setting.RequestedValue = runtimeStatus.Runtime.BaseUrl;
                }
            }

            foreach (var item in RuntimeStatuses)
            {
                item.IsSelected = ReferenceEquals(item, runtimeStatus);
            }

            StatusText = $"{runtimeStatus.Runtime.DisplayName} validated. Apply Changes to commit the runtime switch safely.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        var changeSet = new ConfigurationChangeSet();
        foreach (var setting in Settings.Where(s => s.IsDirty && !string.IsNullOrEmpty(s.RequestedValue)))
        {
            changeSet.Settings[setting.Key] = setting.RequestedValue;
        }

        if (changeSet.Settings.Count == 0)
        {
            StatusText = "No changes to apply.";
            return;
        }

        IsBusy = true;
        StatusText = "Running configuration transaction...";
        try
        {
            var transaction = await _transactionService.ApplyChangeSetAsync(changeSet);

            foreach (var setting in Settings)
            {
                var report = transaction.Reports.LastOrDefault(r => r.SettingKey == setting.Key);
                if (report != null)
                {
                    setting.SetState(report.State, report.Message);
                    setting.CurrentValue = report.EffectiveValue ?? report.SavedValue ?? setting.CurrentValue;
                }
            }

            StatusText = transaction.Status switch
            {
                ConfigurationTransactionStatus.Committed => $"Committed ({transaction.Reports.Count(r => r.State == ConfigurationChangeState.Verified)} verified).",
                ConfigurationTransactionStatus.RolledBack => "Rolled back — one or more settings failed validation.",
                ConfigurationTransactionStatus.Failed => "Transaction failed at preflight.",
                _ => transaction.Status.ToString()
            };

            Transactions.Insert(0, transaction);
            await ReloadHistoryAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RollbackProfileAsync()
    {
        if (SelectedProfile == null) return;
        IsBusy = true;
        try
        {
            foreach (var setting in Settings)
            {
                if (SelectedProfile.Settings.TryGetValue(setting.Key, out var value))
                {
                    setting.RequestedValue = value;
                }
            }
            StatusText = $"Profile '{SelectedProfile.Name}' loaded into the settings editor.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        if (string.IsNullOrWhiteSpace(NewProfileName))
        {
            StatusText = "Profile name is required.";
            return;
        }

        var settings = Settings
            .Where(s => !string.IsNullOrEmpty(s.RequestedValue) && s.RequestedValue != s.CurrentValue)
            .ToDictionary(s => s.Key, s => s.RequestedValue);

        if (SelectedProfile != null && Profiles.Contains(SelectedProfile))
        {
            SelectedProfile.Settings = settings;
            SelectedProfile.Model = string.IsNullOrWhiteSpace(NewProfileModel) ? SelectedProfile.Model : NewProfileModel;
            SelectedProfile.Description = NewProfileDescription;
            await _profileService.UpdateProfileAsync(SelectedProfile);
            StatusText = $"Profile '{SelectedProfile.Name}' updated.";
        }
        else
        {
            var profile = await _profileService.CreateProfileAsync(
                NewProfileName,
                NewProfileDescription,
                string.IsNullOrWhiteSpace(NewProfileModel) ? null : NewProfileModel,
                settings);
            Profiles.Add(profile);
            SelectedProfile = profile;
            StatusText = $"Profile '{profile.Name}' created.";
        }

        await ReloadProfilesAsync();
    }

    [RelayCommand]
    private async Task ActivateProfileAsync()
    {
        if (SelectedProfile == null) return;
        await _profileService.SetActiveAsync(SelectedProfile.Id);
        await ReloadProfilesAsync();
        StatusText = $"Profile '{SelectedProfile.Name}' is now active.";
    }

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile == null) return;
        await _profileService.DeleteAsync(SelectedProfile.Id);
        await ReloadProfilesAsync();
        StatusText = $"Profile '{SelectedProfile.Name}' deleted.";
    }

    public void Dispose()
    {
    }
}

public partial class RuntimeStatusItemViewModel : ObservableObject
{
    public RuntimeStatusItemViewModel(RuntimeEndpointDescriptor runtime)
    {
        Runtime = runtime;
    }

    public RuntimeEndpointDescriptor Runtime { get; }
    public string DisplayName => Runtime.DisplayName;
    public string RuntimeType => Runtime.RuntimeType;
    public string BaseUrl => Runtime.BaseUrl;
    public string RestartText => Runtime.RequiresRestart ? "restart applies" : "live switch";

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isHealthy;

    [ObservableProperty]
    private string _healthText = "Checking";

    [ObservableProperty]
    private string _detailText = "";

    public string SelectedText => IsSelected ? "ACTIVE" : "AVAILABLE";
    public string HealthBrush => IsHealthy ? "#3DD6A8" : "#F2B441";

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(SelectedText));
    }

    partial void OnIsHealthyChanged(bool value)
    {
        OnPropertyChanged(nameof(HealthBrush));
    }
}

public sealed class AgentIntegrationItemViewModel
{
    public AgentIntegrationItemViewModel(string name, bool installed, string surface, string detail)
    {
        Name = name;
        Installed = installed;
        Surface = surface;
        Detail = detail;
    }

    public string Name { get; }
    public bool Installed { get; }
    public string Status => Installed ? "Installed" : "Not found";
    public string Surface { get; }
    public string Detail { get; }
    public string StatusBrush => Installed ? "#3DD6A8" : "#F2B441";
}
