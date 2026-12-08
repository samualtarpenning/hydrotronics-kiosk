using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.Controls;

public sealed class MoistureRing : Control
{
    public static readonly StyledProperty<double> PercentProperty =
        AvaloniaProperty.Register<MoistureRing, double>(nameof(Percent));

    static MoistureRing() => AffectsRender<MoistureRing>(PercentProperty);

    public double Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 8)
            return;

        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var thickness = size < 80 ? 5.5 : Math.Clamp(size * 0.078, 14, 22);
        var radius = size / 2 - thickness / 2 - 1;
        var percent = Math.Clamp(Percent, 0, 100);
        var track = new Pen(Palette.TrackBrush, thickness, lineCap: PenLineCap.Round);
        var fillBrush = percent < 32 ? Palette.StrawberryBrush : Palette.LeafBrightBrush;
        var fill = new Pen(fillBrush, thickness, lineCap: PenLineCap.Round);

        context.DrawGeometry(null, track, Arcs.Arc(center, radius, 135, 270));
        var sweep = 270d * percent / 100d;
        if (sweep > 0.6)
            context.DrawGeometry(null, fill, Arcs.Arc(center, radius, 135, sweep));
    }
}
