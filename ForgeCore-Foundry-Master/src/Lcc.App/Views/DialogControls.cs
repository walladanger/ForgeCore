using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lcc.App.Views;

/// <summary>Shared control factories for the dashboard pop-out windows and dialogs.</summary>
internal static class DialogControls
{
    public static TextBlock Label(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 10,
        FontWeight = FontWeight.Bold,
        Foreground = new SolidColorBrush(Color.Parse("#718096"))
    };

    public static Button IconButton(string content, string tip, Func<Task> action)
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

    public static Button PrimaryButton(string content, double cornerRadius = 8) => new()
    {
        Content = content,
        Padding = new Avalonia.Thickness(16, 8),
        CornerRadius = new Avalonia.CornerRadius(cornerRadius),
        Background = new SolidColorBrush(Color.Parse("#6E8BFF")),
        Foreground = Brushes.White,
        FontWeight = FontWeight.SemiBold
    };

    public static Button SecondaryButton(string content, double cornerRadius = 8) => new()
    {
        Content = content,
        Padding = new Avalonia.Thickness(16, 8),
        CornerRadius = new Avalonia.CornerRadius(cornerRadius),
        Background = new SolidColorBrush(Color.Parse("#232A36")),
        Foreground = Brushes.White
    };
}
