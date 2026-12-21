namespace WindowsOptimizer.App.Controls;

using System.Windows;
using System.Windows.Media;

/// <summary>Tiny history chart (0-100 scale). Replace Values with a new list to redraw.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline), new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public const int Capacity = 60;

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var grid = TryFindResource("BorderPrimary") as Brush ?? Brushes.Gray;
        dc.DrawLine(new Pen(grid, 1), new Point(0, ActualHeight - 0.5), new Point(ActualWidth, ActualHeight - 0.5));

        var v = Values;
        if (v == null || v.Count < 2 || ActualWidth < 4 || ActualHeight < 4) return;

        var step = ActualWidth / (Capacity - 1);
        var x0 = ActualWidth - (v.Count - 1) * step; // newest sample sits at the right edge
        Point P(int i) => new(x0 + i * step, ActualHeight - 2 - Math.Clamp(v[i], 0, 100) / 100 * (ActualHeight - 4));

        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(P(0), false, false);
            for (var i = 1; i < v.Count; i++) c.LineTo(P(i), true, true);
        }
        line.Freeze();

        var area = new StreamGeometry();
        using (var c = area.Open())
        {
            c.BeginFigure(new Point(x0, ActualHeight), true, true);
            for (var i = 0; i < v.Count; i++) c.LineTo(P(i), true, false);
            c.LineTo(new Point(P(v.Count - 1).X, ActualHeight), true, false);
        }
        area.Freeze();

        var fill = Stroke.CloneCurrentValue();
        fill.Opacity = 0.18;
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(Stroke, 1.8) { LineJoin = PenLineJoin.Round }, line);
    }
}
