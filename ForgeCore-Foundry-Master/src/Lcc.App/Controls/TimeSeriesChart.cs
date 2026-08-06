using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    private Point _pointerPosition;
    private bool _isPointerOverPlot;

    public static readonly DirectProperty<TimeSeriesChart, IEnumerable<TimeSeriesChartLane>> LanesProperty =
        AvaloniaProperty.RegisterDirect<TimeSeriesChart, IEnumerable<TimeSeriesChartLane>>(
            nameof(Lanes),
            chart => chart.Lanes,
            (chart, lanes) => chart.Lanes = lanes);

    public static readonly StyledProperty<bool> WallClockLabelsProperty =
        AvaloniaProperty.Register<TimeSeriesChart, bool>(nameof(WallClockLabels), false);

    public static readonly StyledProperty<bool> ShowChronologicalTimeProperty =
        AvaloniaProperty.Register<TimeSeriesChart, bool>(nameof(ShowChronologicalTime), true);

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

    public bool ShowChronologicalTime
    {
        get => GetValue(ShowChronologicalTimeProperty);
        set => SetValue(ShowChronologicalTimeProperty, value);
    }

    static TimeSeriesChart()
    {
        AffectsRender<TimeSeriesChart>(LanesProperty, WallClockLabelsProperty, ShowChronologicalTimeProperty);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointerPosition = e.GetPosition(this);
        _isPointerOverPlot = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOverPlot = false;
        InvalidateVisual();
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
        var hoverBrush = new SolidColorBrush(Color.Parse("#DCE7FF"));
        var hoverBgBrush = new SolidColorBrush(Color.Parse("#D40A1018"));

        const double leftAxis = 88;
        const double rightPad = 18;
        const double topPad = 8;
        const double bottomAxis = 48;
        const double laneGap = 14;

        var plotLeft = leftAxis;
        var plotRight = Math.Max(plotLeft + 12, bounds.Width - rightPad);
        var plotWidth = plotRight - plotLeft;
        var availableHeight = Math.Max(24, bounds.Height - topPad - bottomAxis - (laneGap * (lanes.Count - 1)));
        var laneHeight = availableHeight / lanes.Count;
        var maxCount = Math.Max(2, lanes.Max(lane => lane.Values.Count()));
        var laneRects = new List<(TimeSeriesChartLane Lane, Rect Rect, List<double> Values, double Min, double Max)>();

        for (var laneIndex = 0; laneIndex < lanes.Count; laneIndex++)
        {
            var lane = lanes[laneIndex];
            var values = lane.Values.ToList();
            var top = topPad + laneIndex * (laneHeight + laneGap);
            var rect = new Rect(plotLeft, top, plotWidth, laneHeight);
            var (min, max) = GetScale(lane.Unit, values);
            laneRects.Add((lane, rect, values, min, max));

            context.DrawLine(new Pen(gridBrush, 1), new Point(rect.Left, rect.Top + rect.Height / 2), new Point(rect.Right, rect.Top + rect.Height / 2));
            context.DrawLine(new Pen(gridBrush, 1), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Bottom));

            DrawText(context, lane.Label, lane.LineBrush, 10, new Point(8, rect.Top), leftAxis - 16);
            DrawText(context, FormatAxisValue(max, lane.Unit), textBrush, 9, new Point(8, rect.Top + 14), leftAxis - 16);
            if (rect.Height > 26)
            {
                DrawText(context, FormatAxisValue(min, lane.Unit), mutedBrush, 8, new Point(8, rect.Bottom - 11), leftAxis - 16);
            }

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

        var axisY = bounds.Height - bottomAxis + 4;
        context.DrawLine(new Pen(axisBrush, 1), new Point(plotLeft, axisY), new Point(plotRight, axisY));

        var labels = BuildTimeLabels(maxCount);
        for (var i = 0; i < labels.Count; i++)
        {
            var x = plotLeft + plotWidth * i / (labels.Count - 1);
            context.DrawLine(new Pen(axisBrush, 1), new Point(x, axisY - 4), new Point(x, axisY + 4));
            DrawText(context, labels[i].Chronological, textBrush, 10, new Point(x - 34, axisY + 8), 74);
            DrawText(context, labels[i].Relative, mutedBrush, 8, new Point(x - 18, axisY + 23), 42);
        }

        if (_isPointerOverPlot && _pointerPosition.X >= plotLeft && _pointerPosition.X <= plotRight &&
            _pointerPosition.Y >= topPad && _pointerPosition.Y <= axisY)
        {
            DrawHoverReadout(context, laneRects, plotLeft, plotRight, plotWidth, maxCount, hoverBrush, hoverBgBrush, textBrush);
        }
    }

    private void DrawHoverReadout(
        DrawingContext context,
        IReadOnlyList<(TimeSeriesChartLane Lane, Rect Rect, List<double> Values, double Min, double Max)> laneRects,
        double plotLeft,
        double plotRight,
        double plotWidth,
        int maxCount,
        IBrush hoverBrush,
        IBrush hoverBgBrush,
        IBrush textBrush)
    {
        var relative = Math.Clamp((_pointerPosition.X - plotLeft) / Math.Max(1, plotWidth), 0, 1);
        var globalIndex = (int)Math.Round(relative * (maxCount - 1));
        var crosshairX = plotLeft + globalIndex * (plotWidth / Math.Max(1, maxCount - 1));

        var top = laneRects.Min(item => item.Rect.Top);
        var bottom = laneRects.Max(item => item.Rect.Bottom);
        context.DrawLine(new Pen(hoverBrush, 1), new Point(crosshairX, top), new Point(crosshairX, bottom));

        var labelX = crosshairX < (plotLeft + plotRight) / 2 ? crosshairX + 8 : crosshairX - 176;
        var labelY = Math.Max(4, _pointerPosition.Y - 18);
        var rowCount = laneRects.Count(item => TryGetNearestValue(item.Values, maxCount, globalIndex, out _));
        var boxHeight = Math.Max(26, 18 + rowCount * 18);
        context.DrawRectangle(hoverBgBrush, new Pen(new SolidColorBrush(Color.Parse("#5C6474")), 1), new Rect(labelX, labelY, 168, boxHeight), 5);
        DrawText(context, BuildHoverTimeLabel(maxCount, globalIndex), hoverBrush, 9, new Point(labelX + 7, labelY + 5), 154);

        var row = 0;
        foreach (var item in laneRects)
        {
            if (!TryGetNearestValue(item.Values, maxCount, globalIndex, out var value))
            {
                continue;
            }

            var normalized = (value - item.Min) / Math.Max(0.0001, item.Max - item.Min);
            var y = item.Rect.Bottom - Math.Clamp(normalized, 0, 1) * Math.Max(4, item.Rect.Height - 4) - 2;
            context.DrawEllipse(item.Lane.LineBrush, null, new Point(crosshairX, y), 3.8, 3.8);

            DrawText(
                context,
                $"{item.Lane.Label}: {FormatAxisValue(value, item.Lane.Unit)}",
                textBrush,
                9,
                new Point(labelX + 7, labelY + 22 + row * 18),
                154);
            row++;
        }
    }

    private static bool TryGetNearestValue(IReadOnlyList<double> values, int maxCount, int globalIndex, out double value)
    {
        var startIndex = maxCount - values.Count;
        var localIndex = globalIndex - startIndex;
        if (localIndex < 0 || localIndex >= values.Count)
        {
            value = 0;
            return false;
        }

        value = values[localIndex];
        return true;
    }

    private string BuildHoverTimeLabel(int pointCount, int globalIndex)
    {
        if (ShowChronologicalTime || WallClockLabels)
        {
            var secondsAgo = Math.Max(0, pointCount - 1 - globalIndex);
            var clock = DateTime.Now.AddSeconds(-secondsAgo).ToString("h:mm:ss tt", CultureInfo.CurrentCulture);
            var relative = globalIndex >= pointCount - 1 ? "now" : $"-{secondsAgo}s";
            return $"{clock} / {relative}";
        }

        return globalIndex >= pointCount - 1
            ? "now"
            : $"-{pointCount - 1 - globalIndex}s";
    }

    private List<(string Chronological, string Relative)> BuildTimeLabels(int pointCount)
    {
        var span = Math.Max(60, pointCount);
        var offsets = new[] { span, span * 3 / 4, span / 2, span / 4, 0 };
        var now = DateTime.Now;
        return offsets
            .Select(secondsAgo =>
            {
                var chronological = ShowChronologicalTime || WallClockLabels
                    ? now.AddSeconds(-secondsAgo).ToString("h:mm:ss tt", CultureInfo.CurrentCulture)
                    : secondsAgo == 0 ? "now" : $"-{secondsAgo}s";
                var relative = secondsAgo == 0 ? "now" : $"-{secondsAgo}s";
                return (chronological, relative);
            })
            .ToList();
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
