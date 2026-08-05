using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lcc.App.Controls;

/// <summary>
/// Compact benchmark signature chart used by benchmark cards.
/// </summary>
public class BenchmarkVisual : Control
{
    private readonly List<double> _values = new();
    private readonly List<double> _secondaryValues = new();
    private IEnumerable<double> _valuesBinding = Array.Empty<double>();
    private IEnumerable<double> _secondaryValuesBinding = Array.Empty<double>();

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<BenchmarkVisual, IBrush?>(nameof(AccentBrush), new SolidColorBrush(Color.Parse("#6E8BFF")));

    public static readonly StyledProperty<IBrush?> SecondaryBrushProperty =
        AvaloniaProperty.Register<BenchmarkVisual, IBrush?>(nameof(SecondaryBrush), new SolidColorBrush(Color.Parse("#FFAA22")));

    public static readonly StyledProperty<string> LeftLabelProperty =
        AvaloniaProperty.Register<BenchmarkVisual, string>(nameof(LeftLabel), "cold");

    public static readonly StyledProperty<string> RightLabelProperty =
        AvaloniaProperty.Register<BenchmarkVisual, string>(nameof(RightLabel), "steady");

    public static readonly StyledProperty<string> AxisLabelProperty =
        AvaloniaProperty.Register<BenchmarkVisual, string>(nameof(AxisLabel), "lower is better");

    public static readonly StyledProperty<string> GoalLabelProperty =
        AvaloniaProperty.Register<BenchmarkVisual, string>(nameof(GoalLabel), "target");

    public static readonly StyledProperty<string> CaptionProperty =
        AvaloniaProperty.Register<BenchmarkVisual, string>(nameof(Caption), "Each dot is one sampled benchmark phase.");

    public static readonly DirectProperty<BenchmarkVisual, IEnumerable<double>> ValuesProperty =
        AvaloniaProperty.RegisterDirect<BenchmarkVisual, IEnumerable<double>>(
            nameof(Values),
            o => o.Values,
            (o, v) => o.Values = v);

    public static readonly DirectProperty<BenchmarkVisual, IEnumerable<double>> SecondaryValuesProperty =
        AvaloniaProperty.RegisterDirect<BenchmarkVisual, IEnumerable<double>>(
            nameof(SecondaryValues),
            o => o.SecondaryValues,
            (o, v) => o.SecondaryValues = v);

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public IBrush? SecondaryBrush
    {
        get => GetValue(SecondaryBrushProperty);
        set => SetValue(SecondaryBrushProperty, value);
    }

    public string LeftLabel
    {
        get => GetValue(LeftLabelProperty);
        set => SetValue(LeftLabelProperty, value);
    }

    public string RightLabel
    {
        get => GetValue(RightLabelProperty);
        set => SetValue(RightLabelProperty, value);
    }

    public string AxisLabel
    {
        get => GetValue(AxisLabelProperty);
        set => SetValue(AxisLabelProperty, value);
    }

    public string GoalLabel
    {
        get => GetValue(GoalLabelProperty);
        set => SetValue(GoalLabelProperty, value);
    }

    public string Caption
    {
        get => GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    public IEnumerable<double> Values
    {
        get => _valuesBinding;
        set
        {
            UpdateValues(ref _valuesBinding, _values, value);
        }
    }

    public IEnumerable<double> SecondaryValues
    {
        get => _secondaryValuesBinding;
        set
        {
            UpdateValues(ref _secondaryValuesBinding, _secondaryValues, value);
        }
    }

    static BenchmarkVisual()
    {
        AffectsRender<BenchmarkVisual>(
            ValuesProperty,
            SecondaryValuesProperty,
            AccentBrushProperty,
            SecondaryBrushProperty,
            LeftLabelProperty,
            RightLabelProperty,
            AxisLabelProperty,
            GoalLabelProperty,
            CaptionProperty);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        if (bounds.Width < 80 || bounds.Height < 70)
        {
            return;
        }

        var borderBrush = new SolidColorBrush(Color.Parse("#263246"));
        var fillBrush = new SolidColorBrush(Color.FromArgb(125, 6, 14, 22));
        var mutedBrush = new SolidColorBrush(Color.Parse("#6C7B94"));
        var gridBrush = new SolidColorBrush(Color.FromArgb(95, 64, 81, 110));
        var textBrush = new SolidColorBrush(Color.Parse("#B8C9E6"));
        var accent = AccentBrush ?? new SolidColorBrush(Color.Parse("#6E8BFF"));
        var secondary = SecondaryBrush ?? new SolidColorBrush(Color.Parse("#FFAA22"));

        var rect = new Rect(0.5, 0.5, bounds.Width - 1, bounds.Height - 1);
        context.DrawRectangle(fillBrush, new Pen(borderBrush, 1), rect);

        var headerTypeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var textTypeface = new Typeface(FontFamily.Default);
        DrawText(context, Caption, textBrush, 10, new Point(12, 9), headerTypeface, bounds.Width - 24);

        var plotLeft = 46.0;
        var plotTop = 36.0;
        var plotRight = bounds.Width - 16.0;
        var plotBottom = bounds.Height - 26.0;
        var plotWidth = Math.Max(1, plotRight - plotLeft);
        var plotHeight = Math.Max(1, plotBottom - plotTop);

        for (var i = 0; i < 4; i++)
        {
            var x = plotLeft + (plotWidth * i / 3.0);
            context.DrawLine(new Pen(gridBrush, 1), new Point(x, plotTop), new Point(x, plotBottom));
        }

        var targetX = plotLeft + plotWidth * 0.28;
        context.DrawLine(new Pen(gridBrush, 1.4), new Point(targetX, plotTop), new Point(targetX, plotBottom));
        DrawText(context, GoalLabel, mutedBrush, 9, new Point(targetX + 5, plotTop + 3), textTypeface, 110);

        DrawText(context, AxisLabel, mutedBrush, 9, new Point(10, plotTop + 3), textTypeface, 34);
        DrawText(context, LeftLabel, mutedBrush, 9, new Point(plotLeft, bounds.Height - 20), textTypeface, 90);
        DrawText(context, RightLabel, mutedBrush, 9, new Point(plotRight - 72, bounds.Height - 20), textTypeface, 72);

        DrawDotStream(context, _secondaryValues, secondary, plotLeft, plotTop, plotWidth, plotHeight, -5);
        DrawDotStream(context, _values, accent, plotLeft, plotTop, plotWidth, plotHeight, 5);
    }

    private void UpdateValues(ref IEnumerable<double> binding, List<double> target, IEnumerable<double>? value)
    {
        if (ReferenceEquals(value, binding))
        {
            return;
        }

        if (binding is INotifyCollectionChanged oldObservable)
        {
            oldObservable.CollectionChanged -= OnValuesChanged;
        }

        binding = value ?? Array.Empty<double>();
        target.Clear();
        target.AddRange(binding.Select(Clamp01));

        if (binding is INotifyCollectionChanged newObservable)
        {
            newObservable.CollectionChanged += OnValuesChanged;
        }

        InvalidateVisual();
    }

    private void OnValuesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _values.Clear();
        _values.AddRange(_valuesBinding.Select(Clamp01));
        _secondaryValues.Clear();
        _secondaryValues.AddRange(_secondaryValuesBinding.Select(Clamp01));
        InvalidateVisual();
    }

    private static void DrawDotStream(
        DrawingContext context,
        IReadOnlyList<double> values,
        IBrush brush,
        double plotLeft,
        double plotTop,
        double plotWidth,
        double plotHeight,
        double yOffset)
    {
        if (values.Count == 0)
        {
            return;
        }

        for (var i = 0; i < values.Count; i++)
        {
            var x = plotLeft + values[i] * plotWidth;
            var y = plotTop + (values.Count == 1 ? plotHeight / 2 : plotHeight * i / (values.Count - 1)) + yOffset;
            var radius = i == values.Count - 1 ? 4.4 : 3.4;
            context.DrawEllipse(brush, null, new Point(x, y), radius, radius);
        }
    }

    private static void DrawText(
        DrawingContext context,
        string text,
        IBrush brush,
        double size,
        Point origin,
        Typeface typeface,
        double maxWidth)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            size,
            brush)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 2,
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.DrawText(formatted, origin);
    }

    private static double Clamp01(double value)
    {
        return Math.Max(0.0, Math.Min(1.0, value));
    }
}
