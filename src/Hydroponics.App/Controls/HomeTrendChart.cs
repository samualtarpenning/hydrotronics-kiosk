using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

public sealed class HomeTrendChart : Control
{
    public static readonly StyledProperty<double[]?> ValuesProperty =
        AvaloniaProperty.Register<HomeTrendChart, double[]?>(nameof(Values));

    public static readonly StyledProperty<double?> AxisMinProperty =
        AvaloniaProperty.Register<HomeTrendChart, double?>(nameof(AxisMin));

    public static readonly StyledProperty<double?> AxisMaxProperty =
        AvaloniaProperty.Register<HomeTrendChart, double?>(nameof(AxisMax));

    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<HomeTrendChart, IBrush?>(nameof(LineBrush));

    static HomeTrendChart()
    {
        AffectsRender<HomeTrendChart>(ValuesProperty, AxisMinProperty, AxisMaxProperty, LineBrushProperty);
    }

    public double[]? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public double? AxisMin
    {
        get => GetValue(AxisMinProperty);
        set => SetValue(AxisMinProperty, value);
    }

    public double? AxisMax
    {
        get => GetValue(AxisMaxProperty);
        set => SetValue(AxisMaxProperty, value);
    }

    public IBrush? LineBrush
    {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var values = Values?.Where(double.IsFinite).ToArray() ?? [];
        if (values.Length < 2 || Bounds.Width <= 4 || Bounds.Height <= 4)
            return;

        var min = AxisMin ?? values.Min();
        var max = AxisMax ?? values.Max();
        if (!double.IsFinite(min) || !double.IsFinite(max) || max <= min)
        {
            min = values.Min();
            max = values.Max();
        }

        if (max <= min)
            max = min + 1;

        const double padding = 3;
        var width = Math.Max(1, Bounds.Width - padding * 2);
        var height = Math.Max(1, Bounds.Height - padding * 2);
        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            for (var i = 0; i < values.Length; i++)
            {
                var x = padding + width * i / (values.Length - 1);
                var y = padding + height * (max - values[i]) / (max - min);
                var point = new Point(x, Math.Clamp(y, padding, padding + height));
                if (i == 0)
                    figure.BeginFigure(point, false);
                else
                    figure.LineTo(point);
            }
        }

        context.DrawGeometry(null, new Pen(LineBrush ?? new SolidColorBrush(Color.Parse("#64D2FF")), 1.8)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        }, geometry);
    }
}
