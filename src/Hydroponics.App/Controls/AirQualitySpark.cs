using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

/// <summary>
/// Tiny MQ135 trace for the Home tile. One line, no fill and no effects.
/// </summary>
public class AirQualitySpark : Control
{
    public static readonly StyledProperty<double[]?> SamplesProperty =
        AvaloniaProperty.Register<AirQualitySpark, double[]?>(nameof(Samples));

    public static readonly StyledProperty<double> UsualProperty =
        AvaloniaProperty.Register<AirQualitySpark, double>(nameof(Usual), double.NaN);

    public static readonly StyledProperty<bool> ShowSeriesProperty =
        AvaloniaProperty.Register<AirQualitySpark, bool>(nameof(ShowSeries));

    public static readonly StyledProperty<bool> ShowUsualProperty =
        AvaloniaProperty.Register<AirQualitySpark, bool>(nameof(ShowUsual));

    public static readonly StyledProperty<bool> ShowPlaceholderProperty =
        AvaloniaProperty.Register<AirQualitySpark, bool>(nameof(ShowPlaceholder));

    static AirQualitySpark()
    {
        AffectsRender<AirQualitySpark>(SamplesProperty, UsualProperty, ShowSeriesProperty, ShowUsualProperty, ShowPlaceholderProperty);
    }

    public double[]? Samples
    {
        get => GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public double Usual
    {
        get => GetValue(UsualProperty);
        set => SetValue(UsualProperty, value);
    }

    public bool ShowSeries
    {
        get => GetValue(ShowSeriesProperty);
        set => SetValue(ShowSeriesProperty, value);
    }

    public bool ShowUsual
    {
        get => GetValue(ShowUsualProperty);
        set => SetValue(ShowUsualProperty, value);
    }

    public bool ShowPlaceholder
    {
        get => GetValue(ShowPlaceholderProperty);
        set => SetValue(ShowPlaceholderProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 8 || height < 8)
            return;

        var mid = Math.Round(height / 2) + 0.5;
        if (ShowPlaceholder || !ShowSeries || Samples is not { Length: >= 2 } samples)
        {
            context.DrawLine(new Pen(Brush("#3A4452"), 1.5, new DashStyle([3, 3], 0)), new Point(2, mid), new Point(width - 2, mid));
            return;
        }

        var values = samples.ToList();
        if (ShowUsual && !double.IsNaN(Usual))
            values.Add(Usual);
        var min = values.Min();
        var max = values.Max();
        if (max - min < 1)
        {
            min -= 1;
            max += 1;
        }

        var top = 3d;
        var bottom = height - 3;
        double Y(double value) => bottom - (value - min) / (max - min) * (bottom - top);
        double X(int index) => 2 + index / (double)(samples.Length - 1) * (width - 4);

        if (ShowUsual && !double.IsNaN(Usual))
        {
            var y = Math.Round(Y(Usual)) + 0.5;
            context.DrawLine(new Pen(Brush("#5F6D80"), 1, new DashStyle([3, 3], 0)), new Point(2, y), new Point(width - 2, y));
        }

        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            figure.BeginFigure(new Point(X(0), Y(samples[0])), false);
            for (var i = 1; i < samples.Length; i++)
                figure.LineTo(new Point(X(i), Y(samples[i])));
        }

        context.DrawGeometry(null, new Pen(Brush("#A3D977"), 2)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        }, geometry);
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
