namespace Hydroponics.Core.Readings;

/// <summary>
/// UI assumptions for the MQ135 usual-level comparison. The backend does not send these.
/// Normal readings stay near the median within 20%, and a usual level needs 6 valid samples
/// spanning 30 minutes. Override them in configuration.
/// </summary>
public sealed class AirQualityRules
{
    public const double DefaultNearFraction = 0.20;
    public const int DefaultMinimumBaselinePoints = 6;
    public const int DefaultMinimumBaselineMinutes = 30;

    /// <summary>Fraction of the usual count that still counts as Near usual. 0.20 means ±20%.</summary>
    public double NearFraction { get; set; } = DefaultNearFraction;

    /// <summary>Valid history samples required before the UI stops showing Learning usual level.</summary>
    public int MinimumBaselinePoints { get; set; } = DefaultMinimumBaselinePoints;

    /// <summary>Minutes the valid history must span before a usual level is assumed.</summary>
    public int MinimumBaselineMinutes { get; set; } = DefaultMinimumBaselineMinutes;

    public TimeSpan MinimumBaselineSpan => TimeSpan.FromMinutes(MinimumBaselineMinutes);

    public void Clamp()
    {
        if (NearFraction is <= 0 or >= 1 || double.IsNaN(NearFraction) || double.IsInfinity(NearFraction))
            NearFraction = DefaultNearFraction;
        if (MinimumBaselinePoints < 2)
            MinimumBaselinePoints = DefaultMinimumBaselinePoints;
        if (MinimumBaselineMinutes < 0)
            MinimumBaselineMinutes = DefaultMinimumBaselineMinutes;
    }
}
