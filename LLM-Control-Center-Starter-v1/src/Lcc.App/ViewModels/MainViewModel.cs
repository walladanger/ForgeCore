using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Lcc.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public DashboardViewModel Dashboard { get; }
    public ConfigurationViewModel Configuration { get; }
    public BenchmarksViewModel Benchmarks { get; }

    [ObservableProperty]
    private int _selectedTab;

    public MainViewModel(
        DashboardViewModel dashboard,
        ConfigurationViewModel configuration,
        BenchmarksViewModel benchmarks)
    {
        Dashboard = dashboard;
        Configuration = configuration;
        Benchmarks = benchmarks;
    }

    public async System.Threading.Tasks.Task InitializeAsync()
    {
        await Configuration.InitializeAsync();
        await Benchmarks.InitializeAsync();
    }
}
