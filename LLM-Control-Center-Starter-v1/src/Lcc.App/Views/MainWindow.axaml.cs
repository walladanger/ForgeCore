using Avalonia.Controls;
using Avalonia.Input;
using Lcc.App.ViewModels;
using Lcc.Contracts;

namespace Lcc.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void TransactionBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: ConfigurationTransaction transaction } &&
            DataContext is MainViewModel vm)
        {
            vm.Configuration.SelectedTransaction = transaction;
        }
    }

    private void ResultBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: BenchmarkRunResult result } &&
            DataContext is MainViewModel vm)
        {
            vm.Benchmarks.SelectedResult = result;
        }
    }
}
