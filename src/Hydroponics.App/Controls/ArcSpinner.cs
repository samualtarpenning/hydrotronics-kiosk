using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Hydroponics.App.Controls;

/// <summary>
/// Rotating arc loader for an in-flight relay or alarm command.
/// </summary>
public class ArcSpinner : Control
{
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<ArcSpinner, IBrush?>(nameof(Stroke));

    private readonly DispatcherTimer _timer;
    private double _angle = 40;

    static ArcSpinner()
    {
        AffectsRender<ArcSpinner>(StrokeProperty);
    }

    public ArcSpinner()
    {
        Width = 18;
        Height = 18;
        IsHitTestVisible = false;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) =>
        {
            _angle = (_angle + 24) % 360;
            InvalidateVisual();
        };
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double Angle => _angle;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SyncTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            SyncTimer();
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 8)
            return;

        var stroke = Stroke ?? Brushes.White;
        var thickness = 2.2;
        var radius = (size - thickness) / 2;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var trackBrush = stroke is ISolidColorBrush solid
            ? new SolidColorBrush(solid.Color, 0.28)
            : stroke;
        var track = new Pen(trackBrush, thickness) { LineCap = PenLineCap.Round };
        context.DrawEllipse(null, track, center, radius, radius);

        var start = PointOnCircle(center, radius, _angle);
        var end = PointOnCircle(center, radius, _angle + 110);
        var arc = new StreamGeometry();
        using (var geometry = arc.Open())
        {
            geometry.BeginFigure(start, false);
            geometry.ArcTo(end, new Size(radius, radius), 0, false, SweepDirection.Clockwise);
            geometry.EndFigure(false);
        }

        var bright = new Pen(stroke, thickness + 0.4) { LineCap = PenLineCap.Round };
        context.DrawGeometry(null, bright, arc);
    }

    private void SyncTimer()
    {
        if (IsVisible && VisualRoot is not null)
            _timer.Start();
        else
            _timer.Stop();
    }

    private static Point PointOnCircle(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
    }
}
