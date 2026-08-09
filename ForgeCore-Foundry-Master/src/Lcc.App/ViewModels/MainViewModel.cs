using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Lcc.App.ViewModels;

using System.IO;
using System.Text.Json;

public partial class MainViewModel : ViewModelBase
{
    public DashboardViewModel Dashboard { get; }
    public ConfigurationViewModel Configuration { get; }
    public BenchmarksViewModel Benchmarks { get; }

    [ObservableProperty]
    private int _selectedTab;

    // User settings properties
    [ObservableProperty]
    private bool _verboseLogging;

    [ObservableProperty]
    private string _appLogPath = "";

    [ObservableProperty]
    private string _configDirectory = "";

    [ObservableProperty]
    private string _startupErrorText = "";

    public MainViewModel(
        DashboardViewModel dashboard,
        ConfigurationViewModel configuration,
        BenchmarksViewModel benchmarks)
    {
        Dashboard = dashboard;
        Configuration = configuration;
        Benchmarks = benchmarks;
        SelectedTab = 2;
    }

    public async System.Threading.Tasks.Task InitializeAsync()
    {
        await Configuration.InitializeAsync();
        await Benchmarks.InitializeAsync();
        LoadUserSettings();
    }

    // Persist user settings to file
    public void SaveUserSettings()
    {
        var settings = new UserSettings
        {
            VerboseLogging = this.VerboseLogging,
            AppLogPath = this.AppLogPath,
            ConfigDirectory = this.ConfigDirectory
        };
        settings.Save();
    }

    public void LoadUserSettings()
    {
        var settings = UserSettings.Load();
        this.VerboseLogging = settings.VerboseLogging;
        this.AppLogPath = settings.AppLogPath ?? string.Empty;
        this.ConfigDirectory = settings.ConfigDirectory ?? string.Empty;
    }
}
