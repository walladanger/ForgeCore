using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Lcc.App;
using Lcc.App.Controls;
using Lcc.App.Diagnostics;
using Lcc.App.Themes;
using Lcc.App.ViewModels;
using Lcc.Contracts;

namespace Lcc.App.Views;

public partial class MainWindow : Window
{
    private Flyout? _themeFlyout;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ThemeManager.ThemeChanged += OnThemeChanged;
    }

    private void OnThemeChanged(ThemePreset preset)
    {
        var p = ThemeManager.Current;
        CornerRadius = new Avalonia.CornerRadius(p.CornerRadius);
    }

    private void ThemeButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_themeFlyout != null)
        {
            _themeFlyout.Hide();
            _themeFlyout = null;
            return;
        }

        var panel = new StackPanel { Spacing = 4, MinWidth = 200 };

        var builtInLabel = new TextBlock
        {
            Text = "BUILT-IN PRESETS",
            FontSize = 10,
            FontWeight = Avalonia.Media.FontWeight.Bold,
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#718096")),
            Margin = new Avalonia.Thickness(4, 4, 4, 2)
        };
        panel.Children.Add(builtInLabel);

        foreach (var preset in ThemeManager.GetBuiltInPresets())
        {
            var btn = CreatePresetButton(preset);
            panel.Children.Add(btn);
        }

        var savedPresets = ThemeManager.GetSavedPresets();
        if (savedPresets.Count > 0)
        {
            var savedLabel = new TextBlock
            {
                Text = "SAVED PRESETS",
                FontSize = 10,
                FontWeight = Avalonia.Media.FontWeight.Bold,
                Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#718096")),
                Margin = new Avalonia.Thickness(4, 8, 4, 2)
            };
            panel.Children.Add(savedLabel);

            foreach (var preset in savedPresets)
            {
                var btn = CreatePresetButton(preset);
                panel.Children.Add(btn);
            }
        }

        var separator1 = new Border
        {
            Height = 1,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#232A36")),
            Margin = new Avalonia.Thickness(4, 6)
        };
        panel.Children.Add(separator1);

        var saveBtn = new Button
        {
            Content = "Save Current as Preset...",
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Padding = new Avalonia.Thickness(8, 6),
            CornerRadius = new Avalonia.CornerRadius(6),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#141821")),
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#A0AEC0")),
            FontWeight = Avalonia.Media.FontWeight.SemiBold
        };
        saveBtn.Click += SavePreset_Click;
        panel.Children.Add(saveBtn);

        var loadBtn = new Button
        {
            Content = "Load JSON or Windows .theme...",
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Padding = new Avalonia.Thickness(8, 6),
            CornerRadius = new Avalonia.CornerRadius(6),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#141821")),
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#A0AEC0")),
            FontWeight = Avalonia.Media.FontWeight.SemiBold
        };
        loadBtn.Click += LoadPreset_Click;
        panel.Children.Add(loadBtn);

        _themeFlyout = new Flyout
        {
            Content = panel,
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight
        };

        if (sender is Control anchor)
        {
            _themeFlyout.ShowAt(anchor);
        }
    }

    // New Settings button handler
    private void SettingsButton_Click(object? sender, RoutedEventArgs e)
    {
        var vm = DataContext as MainViewModel;
        if (vm == null) return;

        var panel = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(16) };

        // Verbose logging checkbox
        var verboseCheck = new CheckBox
        {
            Content = "Verbose Logging",
            IsChecked = vm.VerboseLogging,
            FontSize = 12
        };
        panel.Children.Add(verboseCheck);

        // App log path
        var appLogPanel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        var appLogLabel = new TextBlock { Text = "App Log Path:", Width = 100, FontSize = 12 };
        var appLogBox = new TextBox { Text = vm.AppLogPath, Width = 200, FontSize = 12 };
        appLogPanel.Children.Add(appLogLabel);
        appLogPanel.Children.Add(appLogBox);
        panel.Children.Add(appLogPanel);

        // Config directory path
        var configDirPanel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        var configDirLabel = new TextBlock { Text = "Config Dir:", Width = 100, FontSize = 12 };
        var configDirBox = new TextBox { Text = vm.ConfigDirectory, Width = 200, FontSize = 12 };
        configDirPanel.Children.Add(configDirLabel);
        configDirPanel.Children.Add(configDirBox);
        panel.Children.Add(configDirPanel);

        // Buttons
        var buttonPanel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        var saveBtn = new Button { Content = "Save", Padding = new Avalonia.Thickness(12,6), FontSize = 12 };
        var cancelBtn = new Button { Content = "Cancel", Padding = new Avalonia.Thickness(12,6), FontSize = 12 };
        buttonPanel.Children.Add(saveBtn);
        buttonPanel.Children.Add(cancelBtn);
        panel.Children.Add(buttonPanel);

        var flyout = new Flyout
        {
            Content = panel,
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight
        };

        saveBtn.Click += (s, ev) =>
        {
            vm.VerboseLogging = verboseCheck.IsChecked ?? false;
            vm.AppLogPath = appLogBox.Text;
            vm.ConfigDirectory = configDirBox.Text;
            vm.SaveUserSettings();
            flyout.Hide();
        };

        cancelBtn.Click += (s, ev) => flyout.Hide();

        if (sender is Control anchor)
        {
            flyout.ShowAt(anchor);
        }
    }

    private Button CreatePresetButton(ThemePreset preset)
    {
        var isCurrent = ThemeManager.Current.Name == preset.Name;
        var accentColor = isCurrent ? "#6E8BFF" : "#A0AEC0";

        var stack = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };

        var preview = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new Avalonia.CornerRadius(4),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(preset.AccentCyan)),
            BorderThickness = new Avalonia.Thickness(1),
            BorderBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(preset.BorderColor)),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        stack.Children.Add(preview);

        var nameBlock = new TextBlock
        {
            Text = preset.Name.ToUpperInvariant(),
            FontSize = 11,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(accentColor)),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        stack.Children.Add(nameBlock);

        if (isCurrent)
        {
            var check = new TextBlock
            {
                Text = "✓",
                FontSize = 11,
                Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#3DD6A8")),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            stack.Children.Add(check);
        }

        var btn = new Button
        {
            Content = stack,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Padding = new Avalonia.Thickness(8, 5),
            CornerRadius = new Avalonia.CornerRadius(6),
            Background = Avalonia.Media.Brushes.Transparent,
            Tag = preset
        };
        btn.Click += PresetButton_Click;
        return btn;
    }

    private void PresetButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ThemePreset preset })
        {
            ThemeManager.Apply(preset);
            _themeFlyout?.Hide();
            _themeFlyout = null;
        }
    }

    private async void SavePreset_Click(object? sender, RoutedEventArgs e)
    {
        var dialog = new TextInputDialog("Save Preset", "Enter a name for this preset:", ThemeManager.Current.Name);
        await dialog.ShowDialog(this);
        var result = dialog.Result;
        if (!string.IsNullOrWhiteSpace(result))
        {
            var preset = ThemeManager.Current;
            var saved = new ThemePreset
            {
                Name = result,
                Description = preset.Description,
                WindowBg = preset.WindowBg,
                PanelBg = preset.PanelBg,
                HeaderBg = preset.HeaderBg,
                CardBg = preset.CardBg,
                BorderColor = preset.BorderColor,
                TextBoxBg = preset.TextBoxBg,
                TextPrimary = preset.TextPrimary,
                TextSecondary = preset.TextSecondary,
                TextMuted = preset.TextMuted,
                TextDim = preset.TextDim,
                TextDark = preset.TextDark,
                AccentCyan = preset.AccentCyan,
                AccentPurple = preset.AccentPurple,
                AccentGreen = preset.AccentGreen,
                AccentOrange = preset.AccentOrange,
                AccentYellow = preset.AccentYellow,
                AccentBlue = preset.AccentBlue,
                StatusSuccess = preset.StatusSuccess,
                StatusWarning = preset.StatusWarning,
                StatusError = preset.StatusError,
                CornerRadius = preset.CornerRadius,
                CornerRadiusSmall = preset.CornerRadiusSmall,
                BorderThickness = preset.BorderThickness,
                PanelOpacity = preset.PanelOpacity,
                HeaderStyle = preset.HeaderStyle,
                PanelStyle = preset.PanelStyle,
                FontFamily = preset.FontFamily,
                HeaderFontSize = preset.HeaderFontSize,
                TitleFontSize = preset.TitleFontSize,
                ValueFontSize = preset.ValueFontSize
            };
            ThemeManager.SavePreset(saved);
            _themeFlyout?.Hide();
            _themeFlyout = null;
        }
    }

    private async void LoadPreset_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load Theme Preset",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Theme Files") { Patterns = new[] { "*.json", "*.theme" } },
                new FilePickerFileType("ForgeCore JSON") { Patterns = new[] { "*.json" } },
                new FilePickerFileType("Windows Theme") { Patterns = new[] { "*.theme" } }
            }
        });

        if (files.Count > 0)
        {
            try
            {
                using var stream = await files[0].OpenReadAsync();
                using var reader = new System.IO.StreamReader(stream);
                var content = await reader.ReadToEndAsync();
                var preset = files[0].Name.EndsWith(".theme", StringComparison.OrdinalIgnoreCase)
                    ? ThemeManager.CreateFromWindowsTheme(files[0].Name, content)
                    : System.Text.Json.JsonSerializer.Deserialize<ThemePreset>(content);
                if (preset != null)
                {
                    ThemeManager.Apply(preset);
                    if (files[0].Name.EndsWith(".theme", StringComparison.OrdinalIgnoreCase))
                    {
                        ThemeManager.SavePreset(preset);
                    }
                }
            }
            catch (Exception ex)
            {
                var errorDialog = new Window
                {
                    Title = "Error",
                    Width = 350,
                    Height = 160,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#0D1017")),
                    Content = new StackPanel
                    {
                        Spacing = 12,
                        Margin = new Avalonia.Thickness(16),
                        Children =
                        {
                            new TextBlock
                            {
                                Text = $"Failed to load preset:\n{ex.Message}",
                                FontSize = 12,
                                Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#A0AEC0")),
                                TextWrapping = Avalonia.Media.TextWrapping.Wrap
                            },
                            new Button
                            {
                                Content = "OK",
                                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                                Padding = new Avalonia.Thickness(16, 8),
                                CornerRadius = new Avalonia.CornerRadius(6),
                                Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#6E8BFF")),
                                Foreground = Avalonia.Media.Brushes.White
                            }
                        }
                    }
                };
                var okButton = (Button)((StackPanel)errorDialog.Content).Children[1];
                okButton.Click += (s, e) => errorDialog.Close();
                await errorDialog.ShowDialog(this);
            }
            _themeFlyout?.Hide();
            _themeFlyout = null;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (DataContext is MainViewModel vm) vm.SaveUserSettings();
    }

    private void TransactionBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: ConfigurationTransaction transaction } &&
            DataContext is MainViewModel vm)
        {
            vm.Configuration.SelectedTransaction = transaction;
        }
    }

    private void RuntimeValidate_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: RuntimeStatusItemViewModel runtime } &&
            DataContext is MainViewModel vm)
        {
            vm.Configuration.ValidateRuntimeCommand.Execute(runtime);
        }

        e.Handled = true;
    }

    private void ResultBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: BenchmarkRunResult result } &&
            DataContext is MainViewModel vm)
        {
            vm.Benchmarks.SelectedResult = result;
        }
    }

    private void DashboardSensorPanel_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: DashboardSensorPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.SelectSensorPanel(panel);
        }
    }

    private void SensorPanelExpandWindow_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardSensorPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.SelectSensorPanel(panel);
            var window = new SensorPanelWindow(panel, vm.Dashboard);
            window.Show(this);
        }

        e.Handled = true;
    }

    private async void DashboardSensorSettings_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardSensorPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.SelectSensorPanel(panel);
            var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.Settings);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyPanelSettingsChanged(panel, "settings saved.");
        }

        e.Handled = true;
    }

    private async void DashboardSensorSource_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardSensorPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.SelectSensorPanel(panel);
            var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.SensorSource);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyPanelSettingsChanged(panel, "sensor source saved.");
        }

        e.Handled = true;
    }

    private async void DashboardSensorView_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardSensorPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.SelectSensorPanel(panel);
            var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.View);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyPanelSettingsChanged(panel, "view settings saved.");
        }

        e.Handled = true;
    }

    private async void DashboardChartSettings_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardChartPanel panel } &&
            DataContext is MainViewModel vm)
        {
            var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.Settings);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyChartSettingsViewed(panel);
        }

        e.Handled = true;
    }

    private async void DashboardChartSensorSource_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardChartPanel panel } &&
            DataContext is MainViewModel vm)
        {
            var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.SensorSource);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyChartSettingsViewed(panel);
        }

        e.Handled = true;
    }

    private async void DashboardChartView_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardChartPanel panel } &&
            DataContext is MainViewModel vm)
        {
            var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.View);
            await dialog.ShowDialog(this);
            vm.Dashboard.NotifyChartSettingsViewed(panel);
        }

        e.Handled = true;
    }

    private void DashboardChartExpandWindow_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: DashboardChartPanel panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Dashboard.NotifyChartSettingsViewed(panel);
            var window = new DashboardChartWindow(panel, vm.Dashboard);
            window.Show(this);
        }

        e.Handled = true;
    }

    private void BenchmarkPanelBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: BenchmarkPanelItem panel } &&
            DataContext is MainViewModel vm)
        {
            vm.Benchmarks.SelectBenchmarkPanel(panel);
        }
    }

    private void BenchmarkPanelExpand_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: BenchmarkPanelItem panel } &&
            DataContext is MainViewModel vm)
        {
            if (!ReferenceEquals(vm.Benchmarks.SelectedBenchmarkPanel, panel))
            {
                vm.Benchmarks.SelectBenchmarkPanel(panel);
            }
            else
            {
                panel.IsExpanded = !panel.IsExpanded;
            }
        }

        e.Handled = true;
    }

    private async void BenchmarkPanelRun_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: BenchmarkPanelItem panel } &&
            DataContext is MainViewModel vm)
        {
            await vm.Benchmarks.RunBenchmarkPanelAsync(panel);
        }
    }

    private async void ForgeCoreReport_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        if (!vm.Benchmarks.EnsureForgeCoreReportLoaded())
        {
            return;
        }

        var reportWindow = new ForgeCoreReportWindow(vm.Benchmarks);
        await reportWindow.ShowDialog(this);
    }
}

public class SensorPanelWindow : Window
{
    public SensorPanelWindow(DashboardSensorPanel panel, DashboardViewModel dashboard)
    {
        Title = $"{panel.Title} Sensor Detail";
        Width = 620;
        Height = 460;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#0D1017"));
        DataContext = panel;

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto, *, Auto"),
            RowSpacing = 14,
            Margin = new Avalonia.Thickness(18)
        };

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, Auto"),
            ColumnSpacing = 10
        };
        header.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Text = panel.Title,
                    FontSize = 22,
                    FontWeight = FontWeight.Black,
                    Foreground = panel.AccentBrush
                },
                new TextBlock
                {
                    Text = panel.Subtitle,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.Parse("#A0AEC0"))
                }
            }
        });

        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                BuildIconButton("⚙", panel.GearTip, async () =>
                {
                    var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.Settings);
                    await dialog.ShowDialog(this);
                    dashboard.NotifyPanelSettingsChanged(panel, "settings saved.");
                }),
                BuildIconButton("ϟ", panel.SensorTip, async () =>
                {
                    var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.SensorSource);
                    await dialog.ShowDialog(this);
                    dashboard.NotifyPanelSettingsChanged(panel, "sensor source saved.");
                }),
                BuildIconButton("◒", panel.ViewTip, async () =>
                {
                    var dialog = new DashboardPanelSettingsWindow(panel, DashboardPanelSettingsMode.View);
                    await dialog.ShowDialog(this);
                    dashboard.NotifyPanelSettingsChanged(panel, "view settings saved.");
                })
            }
        };
        Grid.SetColumn(controls, 1);
        header.Children.Add(controls);
        root.Children.Add(header);

        var body = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#141821")),
            BorderBrush = panel.AccentBrush,
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(12),
            Padding = new Avalonia.Thickness(16),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto, Auto, *, Auto"),
                RowSpacing = 12,
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = panel.ValueText,
                                FontSize = 54,
                                FontWeight = FontWeight.Light,
                                Foreground = panel.AccentBrush
                            },
                            new TextBlock
                            {
                                Text = panel.Unit,
                                FontSize = 18,
                                Foreground = new SolidColorBrush(Color.Parse("#718096")),
                                VerticalAlignment = VerticalAlignment.Bottom,
                                Margin = new Avalonia.Thickness(6, 0, 0, 12)
                            }
                        }
                    },
                    BuildBoundText("Purpose", nameof(DashboardSensorPanel.Purpose), 1, "#A0AEC0"),
                    new Sparkline
                    {
                        Values = panel.History,
                        LineBrush = panel.AccentBrush,
                        LineThickness = 2.5,
                        Height = 150
                    },
                    BuildDetailStack(panel)
                }
            }
        };
        ((Grid)body.Child).Children[2].SetValue(Grid.RowProperty, 2);
        ((Grid)body.Child).Children[3].SetValue(Grid.RowProperty, 3);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var close = new Button
        {
            Content = "Close",
            Padding = new Avalonia.Thickness(16, 8),
            HorizontalAlignment = HorizontalAlignment.Right,
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#232A36")),
            Foreground = Brushes.White
        };
        close.Click += (_, _) => Close();
        Grid.SetRow(close, 2);
        root.Children.Add(close);
        Content = root;
    }

    private static Button BuildIconButton(string content, string tip, Func<Task> action)
    {
        var button = new Button
        {
            Content = content,
            Padding = new Avalonia.Thickness(8, 5),
            CornerRadius = new Avalonia.CornerRadius(7),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
            BorderThickness = new Avalonia.Thickness(0)
        };
        ToolTip.SetTip(button, tip);
        button.Click += async (_, e) =>
        {
            e.Handled = true;
            await action();
        };
        return button;
    }

    private static TextBlock BuildBoundText(string label, string propertyName, int row, string color)
    {
        var text = new TextBlock
        {
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse(color)),
            TextWrapping = TextWrapping.Wrap
        };
        text.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(propertyName) { StringFormat = $"{label}: {{0}}" });
        Grid.SetRow(text, row);
        return text;
    }

    private static StackPanel BuildDetailStack(DashboardSensorPanel panel)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock
        {
            Text = panel.SensorLine,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = panel.ComponentLine,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#718096")),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = panel.DetailLine,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#FF8A00")),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = panel.HoverDetail,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
            TextWrapping = TextWrapping.Wrap
        });
        return stack;
    }
}

public class DashboardChartWindow : Window
{
    public DashboardChartWindow(DashboardChartPanel panel, DashboardViewModel dashboard)
    {
        Title = $"{panel.Title} - ForgeCore Chart";
        Width = 980;
        Height = 680;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#CC070A10"));
        TransparencyLevelHint = new[]
        {
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur,
            WindowTransparencyLevel.Transparent
        };

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto, *, Auto"),
            RowSpacing = 16,
            Margin = new Avalonia.Thickness(22)
        };

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, Auto"),
            ColumnSpacing = 12
        };
        header.Children.Add(new StackPanel
        {
            Spacing = 7,
            Children =
            {
                new TextBlock
                {
                    Text = panel.Title,
                    FontSize = 24,
                    FontWeight = FontWeight.Black,
                    Foreground = new SolidColorBrush(Color.Parse("#F8FAFC"))
                },
                new TextBlock
                {
                    Text = panel.Summary,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = "Actual clock time is the primary bottom scale. Relative seconds remain underneath for quick recent-history reading.",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#F6AD55")),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        });

        var chart = new TimeSeriesChart
        {
            Lanes = panel.Lanes,
            ShowChronologicalTime = panel.ShowChronologicalTime,
            MinHeight = 430
        };

        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                BuildChartIconButton("⚙", panel.GearTip, async () =>
                {
                    var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.Settings);
                    await dialog.ShowDialog(this);
                    RefreshExpandedChart(panel, chart);
                    dashboard.NotifyChartSettingsViewed(panel);
                }),
                BuildChartIconButton("ϟ", panel.SensorTip, async () =>
                {
                    var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.SensorSource);
                    await dialog.ShowDialog(this);
                    RefreshExpandedChart(panel, chart);
                    dashboard.NotifyChartSettingsViewed(panel);
                }),
                BuildChartIconButton("◒", panel.ViewTip, async () =>
                {
                    var dialog = new DashboardChartSettingsWindow(panel, DashboardChartSettingsMode.View);
                    await dialog.ShowDialog(this);
                    RefreshExpandedChart(panel, chart);
                    dashboard.NotifyChartSettingsViewed(panel);
                })
            }
        };
        Grid.SetColumn(controls, 1);
        header.Children.Add(controls);
        root.Children.Add(header);
        Grid.SetRow(chart, 1);
        root.Children.Add(chart);

        var footer = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, Auto"),
            ColumnSpacing = 12
        };
        footer.Children.Add(new TextBlock
        {
            Text = $"Visible lanes: {panel.LaneSummary}",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#AAB8CF")),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });

        var close = new Button
        {
            Content = "Close",
            Padding = new Avalonia.Thickness(18, 9),
            CornerRadius = new Avalonia.CornerRadius(9),
            Background = new SolidColorBrush(Color.Parse("#1E293B")),
            Foreground = Brushes.White
        };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        footer.Children.Add(close);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
    }

    private static Button BuildChartIconButton(string content, string tip, Func<Task> action)
    {
        var button = new Button
        {
            Content = content,
            Padding = new Avalonia.Thickness(8, 5),
            CornerRadius = new Avalonia.CornerRadius(7),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
            BorderThickness = new Avalonia.Thickness(0)
        };
        ToolTip.SetTip(button, tip);
        button.Click += async (_, e) =>
        {
            e.Handled = true;
            await action();
        };
        return button;
    }

    private static void RefreshExpandedChart(DashboardChartPanel panel, TimeSeriesChart chart)
    {
        chart.Lanes = panel.Lanes;
        chart.ShowChronologicalTime = panel.ShowChronologicalTime;
        chart.InvalidateVisual();
    }
}

public enum DashboardPanelSettingsMode
{
    Settings,
    SensorSource,
    View
}

public enum DashboardChartSettingsMode
{
    Settings,
    SensorSource,
    View
}

public class DashboardPanelSettingsWindow : Window
{
    public DashboardPanelSettingsWindow(DashboardSensorPanel panel, DashboardPanelSettingsMode mode)
    {
        Title = mode switch
        {
            DashboardPanelSettingsMode.SensorSource => $"{panel.Title} Sensor Source",
            DashboardPanelSettingsMode.View => $"{panel.Title} View",
            _ => $"{panel.Title} Settings"
        };
        Width = 660;
        Height = 520;
        MinWidth = 460;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#CC070A10"));
        TransparencyLevelHint = new[]
        {
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur,
            WindowTransparencyLevel.Transparent
        };

        var sourceBox = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(panel.SensorSourceOverride) ? panel.SensorLine : panel.SensorSourceOverride,
            Background = new SolidColorBrush(Color.Parse("#0B0F16")),
            Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderBrush = new SolidColorBrush(Color.Parse("#232A36")),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            MinHeight = 64
        };

        var viewMode = new ComboBox
        {
            ItemsSource = new[] { "line", "shaded line", "progress readout", "gauge-ready" },
            SelectedItem = panel.ViewMode,
            Background = new SolidColorBrush(Color.Parse("#0B0F16")),
            Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"))
        };

        var body = new StackPanel
        {
            Spacing = 14,
            Margin = new Avalonia.Thickness(24),
            Children =
            {
                new TextBlock
                {
                    Text = panel.Title,
                    FontSize = 20,
                    FontWeight = FontWeight.Black,
                    Foreground = panel.AccentBrush
                },
                new TextBlock
                {
                    Text = mode switch
                    {
                        DashboardPanelSettingsMode.SensorSource => "Choose the source label shown on this panel. This now updates the visible panel text immediately. The measured value still comes from real telemetry; this control documents the intended sensor/source.",
                        DashboardPanelSettingsMode.View => "Choose how this sensor should be presented. The saved value is persisted with the dashboard profile and is shown in status text, even while the compact card keeps the stable line/readout layout.",
                        _ => "Set local display preferences for this panel. This dialog is intentionally limited to display behavior; ForgeCore will not tune hardware or apply unsafe thresholds from here."
                    },
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = $"Current reading: {panel.ValueText} {panel.Unit}. Component: {panel.ComponentLine}. Detail: {panel.DetailLine}",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    TextWrapping = TextWrapping.Wrap
                },
                BuildDialogLabel("Sensor/source label"),
                sourceBox,
                BuildDialogLabel("View mode"),
                viewMode
            }
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var save = new Button
        {
            Content = "Save",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#6E8BFF")),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        var cancel = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#232A36")),
            Foreground = Brushes.White
        };
        save.Click += (_, _) =>
        {
            panel.SensorSourceOverride = sourceBox.Text ?? "";
            if (!string.IsNullOrWhiteSpace(sourceBox.Text))
            {
                panel.SensorLine = sourceBox.Text.Trim();
            }
            panel.ViewMode = viewMode.SelectedItem?.ToString() ?? "line";
            Close();
        };
        cancel.Click += (_, _) => Close();
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        body.Children.Add(buttons);

        Content = body;
    }

    private static TextBlock BuildDialogLabel(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 10,
        FontWeight = FontWeight.Bold,
        Foreground = new SolidColorBrush(Color.Parse("#718096"))
    };
}

public class DashboardChartSettingsWindow : Window
{
    public DashboardChartSettingsWindow(DashboardChartPanel panel, DashboardChartSettingsMode mode)
    {
        Title = mode switch
        {
            DashboardChartSettingsMode.SensorSource => $"{panel.Title} Data Sources",
            DashboardChartSettingsMode.View => $"{panel.Title} View Mode",
            _ => $"{panel.Title} Chart Settings"
        };
        Width = 720;
        Height = 560;
        MinWidth = 620;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#CC070A10"));
        TransparencyLevelHint = new[]
        {
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur,
            WindowTransparencyLevel.Transparent
        };

        var showClock = new CheckBox
        {
            Content = "Use chronological clock time as the primary x-axis",
            IsChecked = panel.ShowChronologicalTime,
            Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"))
        };

        var viewMode = new ComboBox
        {
            ItemsSource = new[] { "stacked lanes", "all lanes", "primary lane only" },
            SelectedItem = panel.ViewMode,
            Background = new SolidColorBrush(Color.Parse("#0B0F16")),
            Foreground = new SolidColorBrush(Color.Parse("#E2E8F0")),
            MinWidth = 220
        };

        var laneChecks = new StackPanel { Spacing = 7 };
        var visibleLabels = panel.Lanes.Select(lane => lane.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var lane in panel.AllLanes)
        {
            var check = new CheckBox
            {
                Content = $"{lane.Label} ({lane.Unit})",
                Tag = lane.Label,
                IsChecked = visibleLabels.Contains(lane.Label),
                Foreground = lane.LineBrush
            };
            ToolTip.SetTip(check, $"Show or hide the {lane.Label} lane. Its {lane.Unit} values keep their own vertical scale.");
            laneChecks.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#141821")),
                BorderThickness = new Avalonia.Thickness(0),
                CornerRadius = new Avalonia.CornerRadius(8),
                Padding = new Avalonia.Thickness(10, 8),
                Child = check
            });
        }

        var contextText = mode switch
        {
            DashboardChartSettingsMode.SensorSource =>
                "Choose which telemetry lanes feed this chart. This is the control that fixes the old non-working sensor/source button: unchecked lanes disappear from the graph immediately after Save.",
            DashboardChartSettingsMode.View =>
                "Choose how much data the chart displays. Primary lane only is useful when a low-magnitude line such as cost or energy needs visual attention without the other lanes nearby.",
            _ =>
                "Set the time-axis behavior and review what this chart is explaining. Actual clock time should remain on by default for real-world log comparison before and after hardware changes."
        };

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto, *, Auto"),
            RowSpacing = 16,
            Margin = new Avalonia.Thickness(24)
        };
        root.Children.Add(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock
                {
                    Text = panel.Title,
                    FontSize = 20,
                    FontWeight = FontWeight.Black,
                    Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"))
                },
                new TextBlock
                {
                    Text = contextText,
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(Color.Parse("#A0AEC0")),
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = panel.DetailText,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")),
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = "Mixed-unit lanes keep independent y-scales. Energy and cost do not share the same vertical scale as tokens/sec or TTFT.",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.Parse("#FF8A00")),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        });

        var body = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#99101824")),
            BorderThickness = new Avalonia.Thickness(0),
            CornerRadius = new Avalonia.CornerRadius(14),
            Padding = new Avalonia.Thickness(16),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    BuildDialogLabel("Time scale"),
                    showClock,
                    BuildDialogLabel("View mode"),
                    viewMode,
                    BuildDialogLabel("Displayed data lanes"),
                    laneChecks
                }
            }
        };
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var save = new Button
        {
            Content = "Save",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#6E8BFF")),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        var cancel = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#232A36")),
            Foreground = Brushes.White
        };
        save.Click += (_, _) =>
        {
            panel.ShowChronologicalTime = showClock.IsChecked ?? true;
            panel.ApplyViewMode(viewMode.SelectedItem?.ToString() ?? "stacked lanes");
            if (!panel.ViewMode.Equals("primary lane only", StringComparison.OrdinalIgnoreCase))
            {
                var selected = laneChecks.Children
                    .OfType<Border>()
                    .Select(border => border.Child)
                    .OfType<CheckBox>()
                    .Where(check => check.IsChecked ?? false)
                    .Select(check => check.Tag?.ToString() ?? "")
                    .Where(label => !string.IsNullOrWhiteSpace(label));
                panel.ApplyVisibleLanes(selected);
            }
            Close();
        };
        cancel.Click += (_, _) => Close();
        footer.Children.Add(save);
        footer.Children.Add(cancel);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        Content = root;
    }

    private static TextBlock BuildDialogLabel(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 10,
        FontWeight = FontWeight.Bold,
        Foreground = new SolidColorBrush(Color.Parse("#718096"))
    };
}

public class ForgeCoreReportWindow : Window
{
    private readonly BenchmarksViewModel _benchmarks;
    private readonly TextBlock _statusText;

    public ForgeCoreReportWindow(BenchmarksViewModel benchmarks)
    {
        _benchmarks = benchmarks;
        Title = "ForgeCore Bench Report";
        Width = 920;
        Height = 680;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#0D1017"));

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto, Auto, *, Auto"),
            Margin = new Avalonia.Thickness(18),
            RowSpacing = 12
        };

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, Auto"),
            ColumnSpacing = 12
        };
        header.Children.Add(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock
                {
                    Text = "FORGECORE BENCH REPORT",
                    FontSize = 18,
                    FontWeight = FontWeight.Black,
                    Foreground = new SolidColorBrush(Color.Parse("#E2E8F0"))
                },
                new TextBlock
                {
                    Text = "Native report view generated from run.json. Use exports for clean sharing instead of browser-rendered HTML.",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.Parse("#8AA4C8")),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        });

        var closeButton = new Button
        {
            Content = "Close",
            Padding = new Avalonia.Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#232A36")),
            Foreground = Brushes.White
        };
        closeButton.Click += (_, _) => Close();
        Grid.SetColumn(closeButton, 1);
        header.Children.Add(closeButton);
        root.Children.Add(header);

        var summary = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#141821")),
            BorderBrush = new SolidColorBrush(Color.Parse("#232A36")),
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(12),
            Padding = new Avalonia.Thickness(12),
            Child = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new TextBlock
                    {
                        Text = _benchmarks.ForgeCoreSummaryText,
                        FontSize = 12,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.Parse("#00FF66")),
                        TextWrapping = TextWrapping.Wrap
                    },
                    new TextBlock
                    {
                        Text = $"run.json: {_benchmarks.LastForgeCoreRunJsonPath}",
                        FontSize = 10.5,
                        Foreground = new SolidColorBrush(Color.Parse("#8AA4C8")),
                        TextWrapping = TextWrapping.Wrap
                    },
                    new TextBlock
                    {
                        Text = $"source report.html: {_benchmarks.LastForgeCoreReportPath}",
                        FontSize = 10.5,
                        Foreground = new SolidColorBrush(Color.Parse("#53627A")),
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            }
        };
        Grid.SetRow(summary, 1);
        root.Children.Add(summary);

        var reportText = new TextBox
        {
            Text = _benchmarks.BuildForgeCoreReportText(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            Background = new SolidColorBrush(Color.Parse("#0B0F16")),
            Foreground = new SolidColorBrush(Color.Parse("#CFE1FF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#232A36")),
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(12),
            Padding = new Avalonia.Thickness(12)
        };
        Grid.SetRow(reportText, 2);
        root.Children.Add(reportText);

        var footer = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*, Auto, Auto"),
            ColumnSpacing = 8
        };
        Grid.SetRow(footer, 3);
        _statusText = new TextBlock
        {
            Text = "Ready to export.",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#8AA4C8")),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        footer.Children.Add(_statusText);

        var csvButton = new Button
        {
            Content = "Export CSV",
            Padding = new Avalonia.Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#232A36")),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        Grid.SetColumn(csvButton, 1);
        csvButton.Click += ExportCsv_Click;
        footer.Children.Add(csvButton);

        var pdfButton = new Button
        {
            Content = "Export PDF",
            Padding = new Avalonia.Thickness(14, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse("#6E8BFF")),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold
        };
        Grid.SetColumn(pdfButton, 2);
        pdfButton.Click += ExportPdf_Click;
        footer.Children.Add(pdfButton);

        root.Children.Add(footer);
        Content = root;
    }

    private async void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export ForgeCore report CSV",
            SuggestedFileName = AppVersion.ArtifactName("forgecore-report", "csv"),
            FileTypeChoices = new[]
            {
                new FilePickerFileType("CSV file") { Patterns = new[] { "*.csv" } }
            }
        });

        if (file == null)
        {
            _statusText.Text = "CSV export cancelled.";
            return;
        }

        try
        {
            await _benchmarks.ExportForgeCoreReportCsvAsync(file.Path.LocalPath);
            _statusText.Text = $"CSV exported: {file.Path.LocalPath}";
        }
        catch (Exception exception)
        {
            AppDiagnostics.ReportError(nameof(ForgeCoreReportWindow), exception, "CSV export failed.");
            _statusText.Text = $"CSV export failed: {exception.Message}";
        }
    }

    private async void ExportPdf_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export ForgeCore report PDF",
            SuggestedFileName = AppVersion.ArtifactName("forgecore-report", "pdf"),
            FileTypeChoices = new[]
            {
                new FilePickerFileType("PDF file") { Patterns = new[] { "*.pdf" } }
            }
        });

        if (file == null)
        {
            _statusText.Text = "PDF export cancelled.";
            return;
        }

        try
        {
            await _benchmarks.ExportForgeCoreReportPdfAsync(file.Path.LocalPath);
            _statusText.Text = $"PDF exported: {file.Path.LocalPath}";
        }
        catch (Exception exception)
        {
            AppDiagnostics.ReportError(nameof(ForgeCoreReportWindow), exception, "PDF export failed.");
            _statusText.Text = $"PDF export failed: {exception.Message}";
        }
    }
}

public class TextInputDialog : Window
{
    private readonly TextBox _textBox;
    public string? Result { get; private set; }

    public TextInputDialog(string title, string prompt, string defaultValue = "")
    {
        Title = title;
        Width = 350;
        Height = 160;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#0D1017"));

        var panel = new StackPanel
        {
            Spacing = 12,
            Margin = new Avalonia.Thickness(16)
        };

        var promptBlock = new TextBlock
        {
            Text = prompt,
            FontSize = 12,
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#A0AEC0"))
        };
        panel.Children.Add(promptBlock);

        _textBox = new TextBox
        {
            Text = defaultValue,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#0D1117")),
            Foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#E2E8F0")),
            BorderBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#232A36")),
            CornerRadius = new Avalonia.CornerRadius(6),
            Padding = new Avalonia.Thickness(8, 6)
        };
        _textBox.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter) { Result = _textBox.Text; Close(); }
            else if (e.Key == Key.Escape) Close();
        };
        panel.Children.Add(_textBox);

        var buttonPanel = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right
        };

        var okBtn = new Button
        {
            Content = "OK",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(6),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#6E8BFF")),
            Foreground = Avalonia.Media.Brushes.White,
            FontWeight = Avalonia.Media.FontWeight.SemiBold
        };
        okBtn.Click += (s, e) => { Result = _textBox.Text; Close(); };
        buttonPanel.Children.Add(okBtn);

        var cancelBtn = new Button
        {
            Content = "Cancel",
            Padding = new Avalonia.Thickness(16, 8),
            CornerRadius = new Avalonia.CornerRadius(6),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#232A36")),
            Foreground = Avalonia.Media.Brushes.White
        };
        cancelBtn.Click += (s, e) => Close();
        buttonPanel.Children.Add(cancelBtn);

        panel.Children.Add(buttonPanel);
        Content = panel;

        Opened += (s, e) => _textBox.Focus();
    }

    public new Task ShowDialog(Window owner) => base.ShowDialog(owner);

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Result ??= _textBox.Text;
    }
}
