using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.Controls;

public sealed class ReservoirTank : Control
{
    public static readonly StyledProperty<double> PercentProperty =
        AvaloniaProperty.Register<ReservoirTank, double>(nameof(Percent));

    static ReservoirTank() => AffectsRender<ReservoirTank>(PercentProperty);

    public double Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(0, 1, Math.Max(0, Bounds.Width), Math.Max(0, Bounds.Height - 2));
        if (rect.Width < 4 || rect.Height < 4)
            return;

        var radius = rect.Height / 2;
        context.DrawRectangle(Palette.TrackBrush, new Pen(Palette.LineBrush, 1.5), rect, radius, radius);

        var percent = Math.Clamp(Percent, 0, 100);
        var fillWidth = rect.Width * percent / 100d;
        if (fillWidth <= 0.5)
            return;

        var brush = percent < 25 ? Palette.StrawberryBrush : Palette.LeafBrightBrush;
        using (context.PushClip(new Rect(rect.X, rect.Y, fillWidth, rect.Height)))
            context.DrawRectangle(brush, null, rect, radius, radius);
    }
}
