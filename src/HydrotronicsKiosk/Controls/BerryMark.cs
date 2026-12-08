using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.Controls;

public sealed class BerryMark : Control
{
    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 4 || height < 4)
            return;

        var center = new Point(width * 0.5, height * 0.6);
        var radiusX = width * 0.34;
        var radiusY = height * 0.32;
        context.DrawEllipse(Palette.StrawberryBrush, null, center, radiusX, radiusY);
        context.DrawEllipse(
            Palette.LeafBrightBrush,
            null,
            new Point(width * 0.62, height * 0.28),
            width * 0.22,
            height * 0.13);

        var seed = Math.Max(1, width * 0.045);
        context.DrawEllipse(Palette.CreamBrush, null, new Point(center.X - radiusX * 0.28, center.Y - 1), seed, seed);
        context.DrawEllipse(Palette.CreamBrush, null, new Point(center.X + radiusX * 0.22, center.Y + radiusY * 0.12), seed, seed);
        context.DrawEllipse(Palette.CreamBrush, null, new Point(center.X - radiusX * 0.02, center.Y + radiusY * 0.42), seed, seed);
    }
}
