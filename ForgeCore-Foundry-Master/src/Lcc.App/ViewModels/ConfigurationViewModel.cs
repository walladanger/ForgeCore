using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

public partial class ConfigurationViewModel : ViewModelBase
{
    private readonly ForgeCoreServerConfigurationHandler _handler;
    private readonly ConfigurationTransactionService _transactionService;
    private readonly AuditLogService _auditLog;
    private readonly ProfileService _profileService;

    public ObservableCollection<SettingItemViewModel> Settings { get; } = new();
    public ObservableCollection<RuntimeEndpointDescriptor> Runtimes { get; } = new();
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

    public ConfigurationViewModel(
        ForgeCoreServerConfigurationHandler handler,
        ConfigurationTransactionService transactionService,
        AuditLogService auditLog,
        ProfileService profileService)
    {
        _handler = handler;
        _transactionService = transactionService;
        _auditLog = auditLog;
        _profileService = profileService;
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
        await ReloadHistoryAsync();
        await ReloadProfilesAsync();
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
