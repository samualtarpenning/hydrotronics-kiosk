using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

/// <summary>
/// Decorative pH sparkline drawn at the control's pixel size. Round caps, no stretch, no shadow.
/// </summary>
public class PhSparkline : Control
{
    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 8 || height < 8)
            return;

        Point At(double t)
        {
            var wave = Math.Sin(t * Math.PI * 2.4) * height * 0.16;
            var drift = (t - 0.45) * height * 0.12;
            return new Point(t * (width - 1), height * 0.58 + wave + drift);
        }

        var line = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var lineFigure = line.Open())
        using (var fillFigure = fill.Open())
        {
            var start = At(0);
            lineFigure.BeginFigure(start, false);
            fillFigure.BeginFigure(new Point(0, height), true);
            fillFigure.LineTo(start);
            for (var i = 1; i <= 40; i++)
            {
                var point = At(i / 40d);
                lineFigure.LineTo(point);
                fillFigure.LineTo(point);
            }

            fillFigure.LineTo(new Point(width, height));
            fillFigure.EndFigure(true);
        }

        var ink = Color.Parse("#BF8CFF");
        var gradient = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative)
        };
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, ink.R, ink.G, ink.B), 0));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0, ink.R, ink.G, ink.B), 1));
        context.DrawGeometry(gradient, null, fill);
        context.DrawGeometry(null, new Pen(new SolidColorBrush(ink), 2)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        }, line);
    }
}
