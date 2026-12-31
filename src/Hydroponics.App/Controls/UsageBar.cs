using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

/// <summary>Thin usage bar for the System CPU, memory and disk cards.</summary>
public sealed class UsageBar : Control
{
    public static readonly StyledProperty<double> PercentProperty =
        AvaloniaProperty.Register<UsageBar, double>(nameof(Percent));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<UsageBar, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> TrackProperty =
        AvaloniaProperty.Register<UsageBar, IBrush?>(nameof(Track));

    static UsageBar()
    {
        AffectsRender<UsageBar>(PercentProperty, FillProperty, TrackProperty);
    }

    public double Percent
    {
        get => GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, 6);

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        var track = Track ?? Brushes.Black;
        var fill = Fill ?? Brushes.LimeGreen;
        context.DrawRectangle(track, null, bounds, 3, 3);
        var width = Math.Clamp(Percent, 0, 100) / 100.0 * bounds.Width;
        if (width > 0)
            context.DrawRectangle(fill, null, new Rect(0, 0, width, bounds.Height), 3, 3);
    }
}
