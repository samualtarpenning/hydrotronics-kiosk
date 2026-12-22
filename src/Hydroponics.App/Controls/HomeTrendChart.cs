using System.Globalization;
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
        if (values.Length < 2 || Bounds.Width <= 40 || Bounds.Height <= 24)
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

        const double left = 30;
        const double right = 4;
        const double top = 2;
        const double bottom = 14;
        var width = Math.Max(1, Bounds.Width - left - right);
        var height = Math.Max(1, Bounds.Height - top - bottom);
        var axisBrush = new SolidColorBrush(Color.Parse("#7A8596"));
        var gridBrush = new SolidColorBrush(Color.FromArgb(90, 0x7A, 0x85, 0x96));
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);

        string FormatValue(double value)
        {
            var decimals = Math.Abs(max - min) >= 1 ? 0 : 1;
            return value.ToString("F" + decimals, CultureInfo.InvariantCulture);
        }

        FormattedText Label(string value) => new(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, axisBrush);

        var topLabel = Label(FormatValue(max));
        var bottomLabel = Label(FormatValue(min));
        var startLabel = Label("24h ago");
        var endLabel = Label("Today");
        context.DrawText(topLabel, new Point(0, top - 1));
        context.DrawText(bottomLabel, new Point(0, top + height - bottomLabel.Height + 1));
        context.DrawText(startLabel, new Point(left, Bounds.Height - startLabel.Height));
        context.DrawText(endLabel, new Point(Bounds.Width - endLabel.Width, Bounds.Height - endLabel.Height));
        context.DrawLine(new Pen(gridBrush, 1), new Point(left, top), new Point(left + width, top));
        context.DrawLine(new Pen(gridBrush, 1), new Point(left, top + height), new Point(left + width, top + height));

        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            for (var i = 0; i < values.Length; i++)
            {
                var x = left + width * i / (values.Length - 1);
                var y = top + height * (max - values[i]) / (max - min);
                var point = new Point(x, Math.Clamp(y, top, top + height));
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
