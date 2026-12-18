namespace Hydroponics.App.Controls;

/// <summary>Display-unit series plus the bands, night windows, and pump runs the trends chart draws.</summary>
public sealed class TrendPlot
{
    public static TrendPlot Empty { get; } = new();

    public double[] Values { get; init; } = [];

    /// <summary>X position of each value as a fraction of <c>[from, to]</c>. Empty means even spacing.</summary>
    public double[] Fractions { get; init; } = [];

    /// <summary>Break the series when consecutive fractions differ by more than this. Zero keeps the line continuous.</summary>
    public double GapFraction { get; init; }

    public double AxisMin { get; init; }
    public double AxisMax { get; init; } = 1;
    public bool HasDayBand { get; init; }
    public double DayLow { get; init; }
    public double DayHigh { get; init; }
    public bool HasNightBand { get; init; }
    public double NightLow { get; init; }
    public double NightHigh { get; init; }

    /// <summary>Kept false. Trends no longer draws a day-warning line; the amber marker still marks an out-of-range sample.</summary>
    public bool HasWarning { get; init; }

    public IReadOnlyList<(double From, double To)> Nights { get; init; } = [];
    public IReadOnlyList<(double From, double To)> Pumps { get; init; } = [];
    public int Marker { get; init; } = -1;
    public string SeriesColor { get; init; } = "#4FC3F7";
    public string DayBandText { get; init; } = "";
    public string NightBandText { get; init; } = "";
    public string[] XLabels { get; init; } = [];

    /// <summary>Air quality plots percent of usual. Other metrics stay in their own units.</summary>
    public bool IsRelative { get; init; }

    public bool HasUsual { get; init; }
    public double UsualLow { get; init; }
    public double UsualHigh { get; init; }
}
