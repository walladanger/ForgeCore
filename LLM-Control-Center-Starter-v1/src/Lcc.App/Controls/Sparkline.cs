using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lcc.App.Controls;

/// <summary>
/// A minimal dependency-free sparkline that renders a series of doubles.
/// </summary>
public class Sparkline : Control
{
    private readonly List<double> _values = new();

    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<Sparkline, IBrush?>(nameof(LineBrush), new SolidColorBrush(Color.Parse("#6E8BFF")));

    public static readonly StyledProperty<double> LineThicknessProperty =
        AvaloniaProperty.Register<Sparkline, double>(nameof(LineThickness), 2.0);

    public IBrush? LineBrush
    {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public double LineThickness
    {
        get => GetValue(LineThicknessProperty);
        set => SetValue(LineThicknessProperty, value);
    }

    public static readonly DirectProperty<Sparkline, IEnumerable<double>> ValuesProperty =
        AvaloniaProperty.RegisterDirect<Sparkline, IEnumerable<double>>(
            nameof(Values),
            o => o.Values,
            (o, v) => o.Values = v);

    private IEnumerable<double> _valuesBinding = new List<double>();

    public IEnumerable<double> Values
    {
        get => _valuesBinding;
        set
        {
            if (ReferenceEquals(value, _valuesBinding)) return;

            if (_valuesBinding is INotifyCollectionChanged oldObservable)
            {
                oldObservable.CollectionChanged -= OnValuesChanged;
            }

            _valuesBinding = value ?? new List<double>();
            _values.Clear();
            _values.AddRange(_valuesBinding);

            if (_valuesBinding is INotifyCollectionChanged newObservable)
            {
                newObservable.CollectionChanged += OnValuesChanged;
            }

            InvalidateVisual();
        }
    }

    private void OnValuesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _values.Clear();
        _values.AddRange(_valuesBinding);
        InvalidateVisual();
    }

    static Sparkline()
    {
        AffectsRender<Sparkline>(ValuesProperty, LineBrushProperty, LineThicknessProperty);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_values.Count < 2) return;

        double min = _values.Min();
        double max = _values.Max();
        if (max - min < 0.0001)
        {
            max = min + 1.0;
            min = min - 1.0;
        }

        double w = Bounds.Width;
        double h = Bounds.Height;
        double stepX = w / (_values.Count - 1);

        var points = new List<Point>(_values.Count);
        for (int i = 0; i < _values.Count; i++)
        {
            double x = i * stepX;
            double normalized = (_values[i] - min) / (max - min);
            double y = h - (normalized * (h - 4.0)) - 2.0;
            points.Add(new Point(x, y));
        }

        var geometry = new StreamGeometry();
        using (var gc = geometry.Open())
        {
            gc.BeginFigure(points[0], false);
            for (int i = 1; i < points.Count; i++)
            {
                gc.LineTo(points[i]);
            }
        }

        context.DrawGeometry(null, new Pen(LineBrush ?? Brushes.SteelBlue, LineThickness), geometry);
    }
}
