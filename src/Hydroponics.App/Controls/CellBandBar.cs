using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

/// <summary>
/// 14-day history strip for Home metric tiles: one cell per day, oldest on the left, today on the right.
/// Each cell shows whether that day's readings stayed within target:
///   G = within target (green), W = warning exceeded (amber), C = critical exceeded (red), N = no data (dim grey).
/// Today's cell (rightmost) is drawn with a light outline to mark it as in progress.
/// Days is a string of status letters, e.g. "GGGGWGGGGGCGGG"; shorter strings are padded on the left with N.
/// One lightweight control draws all cells in a single Render pass (no shadows or blur), cheap on a Raspberry Pi 4.
/// Not-installed tiles hide the strip (IsVisible bound to IsInstalled).
/// </summary>
public class CellBandBar : Control
{
    public static readonly StyledProperty<string?> DaysProperty =
        AvaloniaProperty.Register<CellBandBar, string?>(nameof(Days), "GGGGGGGGGGGGGG");
    public static readonly StyledProperty<int> CellCountProperty =
        AvaloniaProperty.Register<CellBandBar, int>(nameof(CellCount), 14);
    public static readonly StyledProperty<IBrush?> OkBrushProperty =
        AvaloniaProperty.Register<CellBandBar, IBrush?>(nameof(OkBrush));
    public static readonly StyledProperty<IBrush?> WarningBrushProperty =
        AvaloniaProperty.Register<CellBandBar, IBrush?>(nameof(WarningBrush));
    public static readonly StyledProperty<IBrush?> CriticalBrushProperty =
        AvaloniaProperty.Register<CellBandBar, IBrush?>(nameof(CriticalBrush));
    public static readonly StyledProperty<IBrush?> NoDataBrushProperty =
        AvaloniaProperty.Register<CellBandBar, IBrush?>(nameof(NoDataBrush));
    public static readonly StyledProperty<IBrush?> TodayOutlineBrushProperty =
        AvaloniaProperty.Register<CellBandBar, IBrush?>(nameof(TodayOutlineBrush));

    static CellBandBar()
    {
        AffectsRender<CellBandBar>(DaysProperty, CellCountProperty, OkBrushProperty, WarningBrushProperty,
            CriticalBrushProperty, NoDataBrushProperty, TodayOutlineBrushProperty);
    }

    public string? Days { get => GetValue(DaysProperty); set => SetValue(DaysProperty, value); }
    public int CellCount { get => GetValue(CellCountProperty); set => SetValue(CellCountProperty, value); }
    public IBrush? OkBrush { get => GetValue(OkBrushProperty); set => SetValue(OkBrushProperty, value); }
    public IBrush? WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }
    public IBrush? CriticalBrush { get => GetValue(CriticalBrushProperty); set => SetValue(CriticalBrushProperty, value); }
    public IBrush? NoDataBrush { get => GetValue(NoDataBrushProperty); set => SetValue(NoDataBrushProperty, value); }
    public IBrush? TodayOutlineBrush { get => GetValue(TodayOutlineBrushProperty); set => SetValue(TodayOutlineBrushProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, 14);

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        int n = Math.Max(2, CellCount);
        if (w <= 0 || h <= 0) return;

        IBrush ok = OkBrush ?? new SolidColorBrush(Color.Parse("#30D158"));
        IBrush warn = WarningBrush ?? new SolidColorBrush(Color.Parse("#FF9F0A"));
        IBrush crit = CriticalBrush ?? new SolidColorBrush(Color.Parse("#FF453A"));
        IBrush none = NoDataBrush ?? new SolidColorBrush(Color.Parse("#222A35"));
        IBrush today = TodayOutlineBrush ?? new SolidColorBrush(Color.Parse("#F5F7FA"));

        string d = (Days ?? "").ToUpperInvariant();
        if (d.Length > n) d = d.Substring(d.Length - n);
        if (d.Length < n) d = new string('N', n - d.Length) + d;

        const double gap = 3;
        const double halo = 2;
        double cw = (w - gap * (n - 1)) / n;
        double cellTop = halo;
        double cellHeight = Math.Max(1, h - halo * 2);
        var outline = new Pen(today, 1.5);

        for (int i = 0; i < n; i++)
        {
            IBrush b = d[i] switch { 'G' => ok, 'W' => warn, 'C' => crit, _ => none };
            double x = i * (cw + gap);
            var cell = new Rect(x, cellTop, Math.Max(1, cw), cellHeight);
            ctx.DrawRectangle(b, null, new RoundedRect(cell, 3));
            if (i == n - 1)
            {
                // Today ring sits 2 px outside the cell so the halo is not clipped into the fill.
                ctx.DrawRectangle(null, outline, new RoundedRect(cell.Inflate(halo), 5));
            }
        }
    }
}
