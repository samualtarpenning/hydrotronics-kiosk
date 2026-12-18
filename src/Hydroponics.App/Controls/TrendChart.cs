using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hydroponics.App.Controls;

/// <summary>
/// Trends plot: y axis, target band, dashed warning, night shading, series, out-of-range marker, and pump lane.
/// </summary>
public class TrendChart : Control
{
    public static readonly StyledProperty<TrendPlot?> PlotProperty =
        AvaloniaProperty.Register<TrendChart, TrendPlot?>(nameof(Plot));

    static TrendChart()
    {
        AffectsRender<TrendChart>(PlotProperty);
    }

    public TrendPlot? Plot
    {
        get => GetValue(PlotProperty);
        set => SetValue(PlotProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var plot = Plot;
        if (plot is null || Bounds.Width < 40 || Bounds.Height < 40)
            return;

        var min = plot.AxisMin;
        var max = plot.AxisMax;
        if (max <= min)
            max = min + 1;

        var left = plot.IsRelative ? 48d : 38d;
        const double right = 8;
        const double top = 10;
        const double labelRow = 20;
        const double pumpRow = 14;
        var plotRect = new Rect(left, top, Math.Max(1, Bounds.Width - left - right), Math.Max(1, Bounds.Height - top - labelRow - pumpRow - 4));
        var pumpRect = new Rect(plotRect.X, plotRect.Bottom + 2, plotRect.Width, pumpRow);

        var axis = Brush("#7A8596");
        var grid = Brush("#1C232E");
        var nightShade = new SolidColorBrush(Color.FromArgb(150, 0x06, 0x08, 0x0B));
        var dayBand = new SolidColorBrush(Color.FromArgb(40, 0x30, 0xD1, 0x58));
        var nightBand = new SolidColorBrush(Color.FromArgb(26, 0x30, 0xD1, 0x58));
        var bandEdge = new SolidColorBrush(Color.FromArgb(90, 0x30, 0xD1, 0x58));
        var warning = Brush("#FF9F0A");
        var seriesColor = Color.Parse(plot.SeriesColor);
        var series = new SolidColorBrush(seriesColor);
        var pump = Brush("#4A5668");
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);

        double X(double fraction) => plotRect.X + Math.Clamp(fraction, 0, 1) * plotRect.Width;
        double Y(double value) => plotRect.Bottom - (value - min) / (max - min) * plotRect.Height;
        double Snap(double y) => Math.Floor(y) + 0.5;
        double FractionAt(int index)
        {
            if (plot.Fractions.Length == plot.Values.Length && index >= 0 && index < plot.Fractions.Length)
                return plot.Fractions[index];
            if (plot.Values.Length <= 1)
                return 1;
            return index / (double)(plot.Values.Length - 1);
        }

        bool BreaksBefore(int index) =>
            plot.GapFraction > 0
            && plot.Fractions.Length == plot.Values.Length
            && index > 0
            && plot.Fractions[index] - plot.Fractions[index - 1] > plot.GapFraction;

        var steps = 7;
        for (var i = 0; i <= steps; i++)
        {
            var value = max - (max - min) * i / steps;
            var y = Snap(Y(value));
            context.DrawLine(new Pen(grid, 1), new Point(plotRect.X, y), new Point(plotRect.Right, y));
            var labelText = value.ToString(max - min >= 20 ? "0" : "0.0", CultureInfo.InvariantCulture) + (plot.IsRelative ? "%" : "");
            var label = Text(labelText, 13, axis, Typeface.Default);
            context.DrawText(label, new Point(plotRect.X - label.Width - 4, y - label.Height / 2));
        }

        foreach (var (from, to) in plot.Nights)
        {
            var x = X(from);
            context.FillRectangle(nightShade, new Rect(x, plotRect.Y, Math.Max(0, X(to) - x), plotRect.Height));
        }

        void Band(double from, double to, double low, double high, IBrush fill)
        {
            if (to <= from || high <= low)
                return;
            var x = X(from);
            var y = Y(high);
            var rect = new Rect(x, y, X(to) - x, Math.Max(0, Y(low) - y));
            context.FillRectangle(fill, rect);
            var edge = new Pen(bandEdge, 1);
            context.DrawLine(edge, new Point(rect.X, Snap(rect.Y)), new Point(rect.Right, Snap(rect.Y)));
            context.DrawLine(edge, new Point(rect.X, Snap(rect.Bottom)), new Point(rect.Right, Snap(rect.Bottom)));
        }

        var daySpans = DaySpans(plot.Nights);
        if (plot.HasNightBand)
        {
            foreach (var (from, to) in plot.Nights)
                Band(from, to, plot.NightLow, plot.NightHigh, nightBand);
        }

        if (plot.HasDayBand && !plot.HasUsual)
        {
            foreach (var (from, to) in daySpans)
                Band(from, to, plot.DayLow, plot.DayHigh, dayBand);
        }

        FormattedText? usualLabel = null;
        Rect usualPill = default;
        if (plot.HasUsual)
        {
            var fill = new SolidColorBrush(Color.FromArgb(70, 0x5F, 0x6D, 0x80));
            var edge = new Pen(new SolidColorBrush(Color.FromArgb(150, 0x7A, 0x85, 0x96)), 1);
            var yTop = Y(plot.UsualHigh);
            var band = new Rect(plotRect.X, yTop, plotRect.Width, Math.Max(0, Y(plot.UsualLow) - yTop));
            context.FillRectangle(fill, band);
            context.DrawLine(edge, new Point(band.Left, Snap(band.Top)), new Point(band.Right, Snap(band.Top)));
            context.DrawLine(edge, new Point(band.Left, Snap(band.Bottom)), new Point(band.Right, Snap(band.Bottom)));
            var mid = Snap(Y((plot.UsualLow + plot.UsualHigh) / 2));
            context.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(210, 0x9B, 0xA6, 0xB5)), 1.25, new DashStyle([5, 4], 0)), new Point(plotRect.X, mid), new Point(plotRect.Right, mid));
            usualLabel = Text("Usual", 12, Brush("#C5CEDA"), typeface);
            usualPill = new Rect(plotRect.X + 6, band.Top - usualLabel.Height - 8, usualLabel.Width + 14, usualLabel.Height + 6);
        }

        var areaBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative)
        };
        areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(70, seriesColor.R, seriesColor.G, seriesColor.B), 0));
        areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, seriesColor.R, seriesColor.G, seriesColor.B), 1));

        void DrawSegment(int start, int end)
        {
            if (end <= start)
                return;
            var area = new StreamGeometry();
            var geometry = new StreamGeometry();
            using (var areaFigure = area.Open())
            using (var figure = geometry.Open())
            {
                var first = new Point(X(FractionAt(start)), Y(plot.Values[start]));
                areaFigure.BeginFigure(new Point(first.X, plotRect.Bottom), true);
                areaFigure.LineTo(first);
                figure.BeginFigure(first, false);
                for (var i = start + 1; i <= end; i++)
                {
                    var point = new Point(X(FractionAt(i)), Y(plot.Values[i]));
                    figure.LineTo(point);
                    areaFigure.LineTo(point);
                }

                var last = new Point(X(FractionAt(end)), Y(plot.Values[end]));
                areaFigure.LineTo(new Point(last.X, plotRect.Bottom));
                areaFigure.EndFigure(true);
            }

            context.DrawGeometry(areaBrush, null, area);
            context.DrawGeometry(null, new Pen(series, 2.4)
            {
                LineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            }, geometry);
        }

        if (plot.Values.Length >= 2)
        {
            var start = 0;
            for (var i = 1; i <= plot.Values.Length; i++)
            {
                if (i < plot.Values.Length && !BreaksBefore(i))
                    continue;
                DrawSegment(start, i - 1);
                start = i;
            }
        }

        if (plot.HasWarning && !plot.HasUsual)
        {
            var pen = new Pen(warning, 1.25, new DashStyle([4, 4], 0));
            var y = Y(plot.Warning);
            foreach (var (from, to) in daySpans)
                context.DrawLine(pen, new Point(X(from), y), new Point(X(to), y));
            if (plot.WarningText.Length > 0 && daySpans.Count > 0)
            {
                var text = Text(plot.WarningText, 13, warning, typeface);
                var anchor = X(daySpans[0].From) + 6;
                var pill = new Rect(anchor, y - text.Height - 10, text.Width + 12, text.Height + 6);
                context.DrawRectangle(Brush("#0D1117"), new Pen(Brush("#8A5A12"), 1), new RoundedRect(pill, 6));
                context.DrawText(text, new Point(pill.X + 6, pill.Y + 3));
            }
        }

        if (usualLabel is not null)
        {
            context.DrawRectangle(Brush("#0D1117"), new Pen(Brush("#5F6D80"), 1), new RoundedRect(usualPill, 6));
            context.DrawText(usualLabel, new Point(usualPill.X + 7, usualPill.Y + 3));
        }

        if (plot.Values.Length == 1)
        {
            var point = new Point(X(FractionAt(0)), Y(plot.Values[0]));
            context.DrawEllipse(series, new Pen(Brush("#0A0D12"), 2), point, 5, 5);
        }
        else if (plot.Values.Length >= 2)
        {
            for (var i = 0; i < plot.Values.Length; i++)
            {
                var isolated = (i == 0 || BreaksBefore(i)) && (i == plot.Values.Length - 1 || BreaksBefore(i + 1));
                if (!isolated)
                    continue;
                var point = new Point(X(FractionAt(i)), Y(plot.Values[i]));
                context.DrawEllipse(series, new Pen(Brush("#0A0D12"), 2), point, 3.5, 3.5);
            }
        }

        if (!plot.HasUsual && plot.Marker >= 0 && plot.Marker < plot.Values.Length)
        {
            var point = new Point(X(FractionAt(plot.Marker)), Y(plot.Values[plot.Marker]));
            context.DrawEllipse(warning, new Pen(Brush("#0A0D12"), 2), point, 4.5, 4.5);
        }

        foreach (var (from, to) in plot.Pumps)
        {
            var x = X(from);
            var bar = new Rect(x, pumpRect.Y + 4, Math.Max(3, X(to) - x), Math.Max(3, pumpRect.Height - 8));
            context.DrawRectangle(pump, null, new RoundedRect(bar, 3));
        }

        for (var hour = 0; hour <= 24; hour += 6)
        {
            var x = X(hour / 24.0);
            context.DrawLine(new Pen(grid, 1), new Point(x, pumpRect.Bottom - 4), new Point(x, pumpRect.Bottom));
        }

        var labels = plot.XLabels.Length == 0 ? ["12 AM", "6 AM", "12 PM", "6 PM", "Now"] : plot.XLabels;
        for (var i = 0; i < labels.Length; i++)
        {
            var text = Text(labels[i], 13, axis, Typeface.Default);
            var fraction = labels.Length == 1 ? 0 : i / (double)(labels.Length - 1);
            var x = X(fraction) - (i == 0 ? 0 : i == labels.Length - 1 ? text.Width : text.Width / 2);
            context.DrawText(text, new Point(Math.Clamp(x, plotRect.X, plotRect.Right - text.Width), pumpRect.Bottom));
        }
    }

    private static List<(double From, double To)> DaySpans(IReadOnlyList<(double From, double To)> nights)
    {
        var spans = new List<(double From, double To)>();
        var cursor = 0d;
        foreach (var (from, to) in nights.OrderBy(span => span.From))
        {
            if (from > cursor + 0.01)
                spans.Add((cursor, from));
            cursor = Math.Max(cursor, to);
        }

        if (cursor < 0.99)
            spans.Add((cursor, 1));
        return spans.Count == 0 ? [(0, 1)] : spans;
    }

    private static FormattedText Text(string value, double size, IBrush brush, Typeface typeface)
    {
        var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);
        text.SetFontFeatures(new FontFeatureCollection { new FontFeature { Tag = "tnum", Value = 1 } });
        return text;
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
