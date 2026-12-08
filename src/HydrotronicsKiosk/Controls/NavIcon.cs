using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.Controls;

public enum NavIconKind
{
    Home,
    Level,
    System,
}

public sealed class NavIcon : TemplatedControl
{
    public static readonly StyledProperty<NavIconKind> KindProperty =
        AvaloniaProperty.Register<NavIcon, NavIconKind>(nameof(Kind));

    static NavIcon() => AffectsRender<NavIcon>(KindProperty, ForegroundProperty);

    public NavIconKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var brush = Foreground ?? Palette.CreamBrush;
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 2 || height < 2)
            return;

        switch (Kind)
        {
            case NavIconKind.Home:
                DrawTower(context, brush, width, height);
                break;
            case NavIconKind.Level:
                var pen = new Pen(brush, Math.Max(1.7, width * 0.12), lineCap: PenLineCap.Round);
                var center = new Point(width / 2, height / 2);
                context.DrawGeometry(null, pen, Arcs.Arc(center, Math.Min(width, height) * 0.32, 200, 280));
                break;
            default:
                var radius = Math.Min(width, height) * 0.13;
                context.DrawEllipse(brush, null, new Point(width * 0.5, height * 0.26), radius, radius);
                context.DrawEllipse(brush, null, new Point(width * 0.26, height * 0.72), radius, radius);
                context.DrawEllipse(brush, null, new Point(width * 0.74, height * 0.72), radius, radius);
                break;
        }
    }

    private static void DrawTower(DrawingContext context, IBrush brush, double width, double height)
    {
        var gap = height * 0.1;
        var barHeight = (height - gap * 2) / 3;
        for (var i = 0; i < 3; i++)
        {
            var inset = (2 - i) * width * 0.12;
            var rect = new Rect(inset, i * (barHeight + gap), width - inset * 2, barHeight);
            context.DrawRectangle(brush, null, rect, 2, 2);
        }
    }
}
