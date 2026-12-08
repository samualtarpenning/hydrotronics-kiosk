using Avalonia;
using Avalonia.Media;

namespace HydrotronicsKiosk.Controls;

internal static class Arcs
{
    public static StreamGeometry Arc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        var start = OnCircle(center, radius, startDegrees);
        var end = OnCircle(center, radius, startDegrees + sweepDegrees);
        context.BeginFigure(start, false);
        context.ArcTo(
            end,
            new Size(radius, radius),
            0,
            Math.Abs(sweepDegrees) > 180,
            SweepDirection.Clockwise,
            true);
        context.EndFigure(false);
        return geometry;
    }

    public static Point OnCircle(Point center, double radius, double degreesClockwiseFromEast)
    {
        var radians = degreesClockwiseFromEast * (Math.PI / 180d);
        return new Point(
            center.X + radius * Math.Cos(radians),
            center.Y + radius * Math.Sin(radians));
    }
}
