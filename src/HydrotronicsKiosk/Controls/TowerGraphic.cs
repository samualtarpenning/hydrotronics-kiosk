using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HydrotronicsKiosk.Theme;

namespace HydrotronicsKiosk.Controls;

public sealed class TowerGraphic : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> PocketsProperty =
        AvaloniaProperty.Register<TowerGraphic, IReadOnlyList<double>?>(nameof(Pockets));

    public static readonly StyledProperty<double> ReservoirProperty =
        AvaloniaProperty.Register<TowerGraphic, double>(nameof(Reservoir));

    static TowerGraphic() => AffectsRender<TowerGraphic>(PocketsProperty, ReservoirProperty);

    public IReadOnlyList<double>? Pockets
    {
        get => GetValue(PocketsProperty);
        set => SetValue(PocketsProperty, value);
    }

    public double Reservoir
    {
        get => GetValue(ReservoirProperty);
        set => SetValue(ReservoirProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 20 || height < 40)
            return;

        var pockets = Pockets;
        var count = pockets?.Count ?? 0;
        if (count == 0)
            return;

        var gutter = 28d;
        var bottomReserve = 62d;
        var top = 2d;
        var bodyBottom = height - bottomReserve;
        var bodyHeight = Math.Max(1, bodyBottom - top);
        var centerX = gutter + (width - gutter) / 2d;
        var topHalf = (width - gutter) * 0.24;
        var bottomHalf = (width - gutter) * 0.40;

        double HalfAt(double y)
        {
            var t = Math.Clamp((y - top) / bodyHeight, 0, 1);
            return topHalf + (bottomHalf - topHalf) * t;
        }

        var shell = new StreamGeometry();
        using (var geometry = shell.Open())
        {
            geometry.BeginFigure(new Point(centerX - topHalf, top), true);
            geometry.LineTo(new Point(centerX + topHalf, top));
            geometry.LineTo(new Point(centerX + bottomHalf, bodyBottom));
            geometry.LineTo(new Point(centerX - bottomHalf, bodyBottom));
            geometry.EndFigure(true);
        }

        context.DrawGeometry(Palette.SoilRaisedBrush, new Pen(Palette.LineBrush, 1.5), shell);

        var gap = 7d;
        var pocketHeight = (bodyHeight - gap * (count + 1)) / count;
        var typeface = new Typeface(
            new FontFamily("avares://HydrotronicsKiosk/Assets/Fonts#Outfit, Inter"),
            FontStyle.Normal,
            FontWeight.SemiBold);

        for (var i = 0; i < count; i++)
        {
            var y = top + gap + i * (pocketHeight + gap);
            var midY = y + pocketHeight / 2d;
            var half = Math.Max(8, HalfAt(midY) - 8);
            var x = centerX - half;
            var pocketWidth = half * 2;
            var percent = pockets![i];
            var pocket = new Rect(x, y, pocketWidth, pocketHeight);
            context.DrawRectangle(Palette.TrackBrush, null, pocket, 7, 7);

            var fillHeight = pocketHeight * Math.Clamp(percent, 0, 100) / 100d;
            if (fillHeight > 0.4)
            {
                var brush = percent < 32 ? Palette.StrawberryBrush : Palette.LeafBrightBrush;
                using (context.PushClip(new Rect(x, y + pocketHeight - fillHeight, pocketWidth, fillHeight)))
                    context.DrawRectangle(brush, null, pocket, 7, 7);
            }

            var number = new FormattedText(
                (count - i).ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                14,
                Palette.CreamDimBrush);
            context.DrawText(number, new Point(0, midY - number.Height / 2));
        }

        var cup = new Rect(centerX - bottomHalf, bodyBottom + 8, bottomHalf * 2, 26);
        context.DrawRectangle(Palette.TrackBrush, new Pen(Palette.LineBrush, 1.5), cup, 10, 10);
        var reservoir = Math.Clamp(Reservoir, 0, 100);
        var fillWidth = cup.Width * reservoir / 100d;
        if (fillWidth > 0.5)
        {
            using (context.PushClip(new Rect(cup.X, cup.Y, fillWidth, cup.Height)))
                context.DrawRectangle(Palette.LeafBrightBrush, null, cup, 10, 10);
        }

        var percentText = new FormattedText(
            $"{Math.Round(reservoir):0}%",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            12,
            Palette.CreamBrush);
        context.DrawText(percentText, new Point(cup.X + (cup.Width - percentText.Width) / 2, cup.Y + (cup.Height - percentText.Height) / 2));

        var caption = new FormattedText(
            "Reservoir",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            12,
            Palette.CreamDimBrush);
        context.DrawText(caption, new Point(cup.X + (cup.Width - caption.Width) / 2, cup.Bottom + 4));
    }
}
