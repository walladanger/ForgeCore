using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lcc.App.Controls;

public sealed class TimeSeriesChartLane
{
    public TimeSeriesChartLane(string label, string unit, IEnumerable<double> values, IBrush? lineBrush = null)
    {
        Label = label;
        Unit = unit;
        Values = values;
        LineBrush = lineBrush ?? new SolidColorBrush(Color.Parse("#6E8BFF"));
    }

    public string Label { get; }
    public string Unit { get; }
    public IEnumerable<double> Values { get; }
    public IBrush LineBrush { get; }
}

/// <summary>
/// Axis-aware chart for workstation and LLM telemetry. Mixed units are rendered as stacked lanes.
/// </summary>
public sealed class TimeSeriesChart : Control
{
    private readonly List<IDisposable> _subscriptions = new();
    private IEnumerable<TimeSeriesChartLane> _lanes = Array.Empty<TimeSeriesChartLane>();

    public static readonly DirectProperty<TimeSeriesChart, IEnumerable<TimeSeriesChartLane>> LanesProperty =
        AvaloniaProperty.RegisterDirect<TimeSeriesChart, IEnumerable<TimeSeriesChartLane>>(
            nameof(Lanes),
            chart => chart.Lanes,
            (chart, lanes) => chart.Lanes = lanes);

    public static readonly StyledProperty<bool> WallClockLabelsProperty =
        AvaloniaProperty.Register<TimeSeriesChart, bool>(nameof(WallClockLabels), false);

    public IEnumerable<TimeSeriesChartLane> Lanes
    {
        get => _lanes;
        set
        {
            if (ReferenceEquals(value, _lanes))
            {
                return;
            }

            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            _subscriptions.Clear();
            _lanes = value ?? Array.Empty<TimeSeriesChartLane>();

            foreach (var lane in _lanes)
            {
                if (lane.Values is INotifyCollectionChanged observable)
                {
                    NotifyCollectionChangedEventHandler handler = (_, _) => InvalidateVisual();
                    observable.CollectionChanged += handler;
                    _subscriptions.Add(new CollectionSubscription(observable, handler));
                }
            }

            InvalidateVisual();
        }
    }

    public bool WallClockLabels
    {
        get => GetValue(WallClockLabelsProperty);
        set => SetValue(WallClockLabelsProperty, value);
    }

    static TimeSeriesChart()
    {
        AffectsRender<TimeSeriesChart>(LanesProperty, WallClockLabelsProperty);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var bounds = Bounds;
        var lanes = Lanes.Where(lane => lane.Values.Any()).ToList();
        if (bounds.Width < 120 || bounds.Height < 80 || lanes.Count == 0)
        {
            DrawText(context, "Waiting for telemetry samples", Brushes.Gray, 11, new Point(14, 14), 260);
            return;
        }

        var axisBrush = new SolidColorBrush(Color.Parse("#5C6474"));
        var gridBrush = new SolidColorBrush(Color.Parse("#243044"));
        var textBrush = new SolidColorBrush(Color.Parse("#A8B3C7"));
        var mutedBrush = new SolidColorBrush(Color.Parse("#728098"));

        const double leftAxis = 58;
        const double rightPad = 14;
        const double topPad = 8;
        const double bottomAxis = 28;
        const double laneGap = 12;

        var plotLeft = leftAxis;
        var plotRight = Math.Max(plotLeft + 12, bounds.Width - rightPad);
        var plotWidth = plotRight - plotLeft;
        var availableHeight = Math.Max(24, bounds.Height - topPad - bottomAxis - (laneGap * (lanes.Count - 1)));
        var laneHeight = availableHeight / lanes.Count;
        var maxCount = Math.Max(2, lanes.Max(lane => lane.Values.Count()));

        for (var laneIndex = 0; laneIndex < lanes.Count; laneIndex++)
        {
            var lane = lanes[laneIndex];
            var values = lane.Values.ToList();
            var top = topPad + laneIndex * (laneHeight + laneGap);
            var rect = new Rect(plotLeft, top, plotWidth, laneHeight);
            var (min, max) = GetScale(lane.Unit, values);

            context.DrawLine(new Pen(gridBrush, 1), new Point(rect.Left, rect.Top + rect.Height / 2), new Point(rect.Right, rect.Top + rect.Height / 2));
            context.DrawLine(new Pen(gridBrush, 1), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Bottom));

            DrawText(context, lane.Label, lane.LineBrush, 10, new Point(8, rect.Top), leftAxis - 12);
            DrawText(context, FormatAxisValue(max, lane.Unit), textBrush, 9, new Point(8, rect.Top + 14), leftAxis - 12);
            DrawText(context, FormatAxisValue(min, lane.Unit), mutedBrush, 9, new Point(8, rect.Bottom - 12), leftAxis - 12);

            if (values.Count < 2)
            {
                continue;
            }

            var stepX = plotWidth / (maxCount - 1);
            var startIndex = maxCount - values.Count;
            var points = new List<Point>(values.Count);
            for (var i = 0; i < values.Count; i++)
            {
                var x = rect.Left + (startIndex + i) * stepX;
                var normalized = (values[i] - min) / Math.Max(0.0001, max - min);
                var y = rect.Bottom - Math.Clamp(normalized, 0, 1) * Math.Max(4, rect.Height - 4) - 2;
                points.Add(new Point(x, y));
            }

            var geometry = new StreamGeometry();
            using (var gc = geometry.Open())
            {
                gc.BeginFigure(points[0], false);
                for (var i = 1; i < points.Count; i++)
                {
                    gc.LineTo(points[i]);
                }
            }

            context.DrawGeometry(null, new Pen(lane.LineBrush, 2), geometry);
            var last = points[^1];
            context.DrawEllipse(lane.LineBrush, null, last, 3.2, 3.2);
        }

        var axisY = bounds.Height - bottomAxis + 6;
        context.DrawLine(new Pen(axisBrush, 1), new Point(plotLeft, axisY), new Point(plotRight, axisY));

        var labels = BuildTimeLabels(maxCount);
        for (var i = 0; i < labels.Count; i++)
        {
            var x = plotLeft + plotWidth * i / (labels.Count - 1);
            context.DrawLine(new Pen(axisBrush, 1), new Point(x, axisY - 4), new Point(x, axisY + 4));
            DrawText(context, labels[i], textBrush, 9, new Point(x - 18, axisY + 7), 42);
        }
    }

    private List<string> BuildTimeLabels(int pointCount)
    {
        if (WallClockLabels)
        {
            var now = DateTime.Now;
            return new List<string>
            {
                now.AddSeconds(-60).ToString("HH:mm:ss", CultureInfo.CurrentCulture),
                now.AddSeconds(-45).ToString("HH:mm:ss", CultureInfo.CurrentCulture),
                now.AddSeconds(-30).ToString("HH:mm:ss", CultureInfo.CurrentCulture),
                now.AddSeconds(-15).ToString("HH:mm:ss", CultureInfo.CurrentCulture),
                now.ToString("HH:mm:ss", CultureInfo.CurrentCulture)
            };
        }

        var span = Math.Max(60, pointCount);
        return new List<string> { $"-{span}s", $"-{span * 3 / 4}s", $"-{span / 2}s", $"-{span / 4}s", "now" };
    }

    private static (double Min, double Max) GetScale(string unit, IReadOnlyCollection<double> values)
    {
        if (unit == "%")
        {
            return (0, 100);
        }

        var min = values.Min();
        var max = values.Max();
        if (double.IsNaN(min) || double.IsNaN(max))
        {
            return (0, 1);
        }

        if (Math.Abs(max - min) < 0.0001)
        {
            max += 1;
            min = Math.Max(0, min - 1);
        }

        var pad = Math.Max((max - min) * 0.16, UnitMinimumPadding(unit));
        return (Math.Max(0, min - pad), max + pad);
    }

    private static double UnitMinimumPadding(string unit) =>
        unit switch
        {
            "ms" => 20,
            "MHz" => 50,
            "W" => 5,
            "C" => 3,
            "tok/s" => 1,
            "req/min" => 1,
            "Wh" => 0.001,
            "USD" => 0.000001,
            _ => 1
        };

    private static string FormatAxisValue(double value, string unit)
    {
        var format = unit is "ms" or "MHz" or "tokens" ? "0" : "0.#";
        return $"{value.ToString(format, CultureInfo.CurrentCulture)} {unit}";
    }

    private static void DrawText(DrawingContext context, string text, IBrush brush, double size, Point origin, double maxWidth)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            size,
            brush)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.DrawText(formatted, origin);
    }

    private sealed class CollectionSubscription : IDisposable
    {
        private readonly INotifyCollectionChanged _source;
        private readonly NotifyCollectionChangedEventHandler _handler;

        public CollectionSubscription(INotifyCollectionChanged source, NotifyCollectionChangedEventHandler handler)
        {
            _source = source;
            _handler = handler;
        }

        public void Dispose()
        {
            _source.CollectionChanged -= _handler;
        }
    }
}
