using System.Globalization;
using System.Text.Json;
using Hydroponics.Core.Contract;

namespace Hydroponics.Core.Readings;

/// <summary>
/// MQ135 air quality as ADC counts, never ppm. Responses name the metric <c>airQuality</c>.
/// A raw reading needs a numeric <c>value</c> from 0 to 1023, unit <c>counts</c>, and quality <c>valid</c>.
/// The backend does not send a usual level or a warm-up field. Warm-up samples are omitted, so a missing
/// reading is "No signal". Near, above, below, and learning are derived here from history.
/// </summary>
public enum AirQualityKind
{
    NoSignal,
    Warming,
    Learning,
    Near,
    Above,
    Below
}

public readonly record struct AirSample(DateTimeOffset Time, double Counts);

public sealed class AirQualityAssessment
{
    public AirQualityKind Kind { get; init; } = AirQualityKind.NoSignal;
    public string Caption { get; init; } = "No signal";
    public double? UsualCounts { get; init; }
    public double? CurrentCounts { get; init; }
    public double? SignedPercent { get; init; }
    public double? TodayLowPercent { get; init; }
    public double? TodayHighPercent { get; init; }
    public double BandLowPercent { get; init; } = 90;
    public double BandHighPercent { get; init; } = 110;
    public double[] SparkCounts { get; init; } = [];

    /// <summary>True when <see cref="UsualCounts"/> was computed here because the backend did not send one.</summary>
    public bool UsualIsAssumed { get; init; }
    public bool ShowSpark => Kind is AirQualityKind.Near or AirQualityKind.Above or AirQualityKind.Below && SparkCounts.Length >= 2;
    public bool ShowUsualLine => ShowSpark && UsualCounts is not null;
    public bool ShowPlaceholder => Kind is AirQualityKind.Warming or AirQualityKind.NoSignal;
    public bool PlotsRelative => Kind is AirQualityKind.Near or AirQualityKind.Above or AirQualityKind.Below && UsualCounts is > 0;
}

public static class AirQualityReading
{
    /// <summary>The name every response uses. History also accepts <c>airquality</c> and <c>air_quality</c>.</summary>
    public const string MetricName = "airQuality";

    /// <summary>
    /// Assumption until the backend sends a wider near-band: a reading within 20% of the usual count is "Near usual".
    /// </summary>
    public const double DefaultNearFraction = AirQualityRules.DefaultNearFraction;

    /// <summary>Assumption: a usual level needs at least six valid samples spanning 30 minutes.</summary>
    public static readonly TimeSpan MinimumBaselineSpan = TimeSpan.FromMinutes(AirQualityRules.DefaultMinimumBaselineMinutes);

    public const int MinimumBaselinePoints = AirQualityRules.DefaultMinimumBaselinePoints;
    public static readonly TimeSpan SparkWindow = TimeSpan.FromHours(2);

    /// <summary>Active usual-level rules. Defaults apply until configuration replaces them.</summary>
    public static AirQualityRules Rules { get; private set; } = new();

    public static void UseRules(AirQualityRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Clamp();
        Rules = rules;
    }

    public static bool IsName(string? metric) =>
        metric is not null
        && (metric.Equals(MetricName, StringComparison.OrdinalIgnoreCase)
            || metric.Equals("air_quality", StringComparison.OrdinalIgnoreCase)
            || metric.Equals("airQuality", StringComparison.OrdinalIgnoreCase)
            || metric.Equals("aqi", StringComparison.OrdinalIgnoreCase));

    public static List<AirSample> Samples(HistoryResponse? history)
    {
        if (history is null)
            return [];
        return history.Points
            .Select(point => (point.Time, Reading: PointCounts(point)))
            .Where(item => item.Reading is double value && value is >= 0 and <= 1023)
            .Select(item => new AirSample(item.Time, item.Reading!.Value))
            .OrderBy(sample => sample.Time)
            .ToList();
    }

    public static AirQualityAssessment Assess(
        DashboardMetricDto? metric,
        IReadOnlyList<AirSample> samples,
        DateTimeOffset now,
        double? todayMin = null,
        double? todayMax = null)
    {
        var usual = ReadUsual(metric);
        var assumed = false;
        var (bandLow, bandHigh) = ReadBand(metric, usual);
        var spark = Sparkline(samples, now);

        // Warm-up is not on the current backend. Only an explicit future flag selects this state.
        // A missing value is "No signal": warm-up samples are not stored as valid readings, and this UI cannot tell that apart from no data.
        if (IsWarming(metric))
            return Result(AirQualityKind.Warming, "Warming up", usual, null, null, null, bandLow, bandHigh, spark, false);

        if (!HasRawValue(metric))
            return Result(AirQualityKind.NoSignal, "No signal", usual, null, null, null, bandLow, bandHigh, spark, false);

        var current = CurrentCounts(metric!);
        var advisory = ReadAdvisory(metric);
        if (advisory == AirQualityKind.Learning || metric!.BaselineReady == false)
            return Learning(current, spark, advisory == AirQualityKind.Learning ? "Calibrating" : null);

        var explicitKind = ReadComparison(metric);
        if (explicitKind == AirQualityKind.Learning)
            return Learning(current, spark);

        if (usual is null)
        {
            usual = Baseline(samples, now);
            assumed = usual is not null;
        }

        if (advisory is AirQualityKind.Near or AirQualityKind.Above)
        {
            var signedAdvisory = Signed(current, usual ?? 0, metric.PercentOfBaseline ?? metric.RelativePercent);
            var todayAdvisory = usual is > 0 ? TodayPercents(usual.Value, todayMin, todayMax) : null;
            return Result(advisory.Value, Caption(advisory.Value), usual, current, usual is > 0 ? signedAdvisory : null, todayAdvisory, bandLow, bandHigh, spark, assumed);
        }

        if (explicitKind is AirQualityKind.Near or AirQualityKind.Above or AirQualityKind.Below && (usual is null || usual <= 0))
            return Result(explicitKind.Value, Caption(explicitKind.Value), null, current, null, null, bandLow, bandHigh, spark, false);

        if (usual is null || usual <= 0)
            return Learning(current, spark);

        var kind = Classify(current, usual.Value, bandLow, bandHigh);
        var signed = Signed(current, usual.Value, metric.PercentOfBaseline ?? metric.RelativePercent);
        var today = TodayPercents(usual.Value, todayMin, todayMax);
        return Result(kind, Caption(kind), usual, current, signed, today, bandLow, bandHigh, spark, assumed);
    }

    /// <summary>A displayable count. Installed, usual, comparison, and warm-up are not required.</summary>
    public static bool HasRawValue(DashboardMetricDto? metric)
    {
        if (metric is null)
            return false;
        var value = CurrentCountsOrNull(metric);
        if (value is not double counts || !double.IsFinite(counts) || counts is < 0 or > 1023)
            return false;
        return !IsSensorFault(metric) && !IsStale(metric) && !IsOffline(metric);
    }

    /// <summary>Hourly buckets often omit <c>value</c> and send <c>average</c> instead.</summary>
    public static double? PointCounts(HistoryPointDto point) => point.Value ?? point.Average;

    public static string FormatSigned(double percent)
    {
        var rounded = (int)Math.Round(percent, MidpointRounding.AwayFromZero);
        var body = Math.Abs(rounded).ToString(CultureInfo.InvariantCulture);
        if (rounded > 0)
            return "+" + body + " %";
        if (rounded < 0)
            return "−" + body + " %";
        return "0 %";
    }

    public static string FormatRange(double low, double high)
    {
        static string Side(double percent)
        {
            var rounded = (int)Math.Round(percent, MidpointRounding.AwayFromZero);
            var body = Math.Abs(rounded).ToString(CultureInfo.InvariantCulture);
            if (rounded > 0)
                return "+" + body;
            if (rounded < 0)
                return "−" + body;
            return "0";
        }

        return $"{Side(low)} / {Side(high)} %";
    }

    public static string FormatCounts(double? counts) =>
        counts is null ? "—" : Math.Round(counts.Value).ToString("0", CultureInfo.InvariantCulture) + " counts";

    private static AirQualityAssessment Learning(double? current, double[] spark, string? caption = null)
    {
        var (low, high) = DefaultBand();
        return Result(AirQualityKind.Learning, caption ?? "Learning usual level", null, current, null, null, low, high, spark, false);
    }

    private static (double Low, double High) DefaultBand() =>
        (100 * (1 - Rules.NearFraction), 100 * (1 + Rules.NearFraction));

    private static AirQualityAssessment Result(
        AirQualityKind kind,
        string caption,
        double? usual,
        double? current,
        double? signed,
        (double Low, double High)? today,
        double bandLow,
        double bandHigh,
        double[] spark,
        bool usualIsAssumed) => new()
    {
        Kind = kind,
        Caption = caption,
        UsualCounts = usual,
        CurrentCounts = current,
        SignedPercent = signed,
        TodayLowPercent = today?.Low,
        TodayHighPercent = today?.High,
        BandLowPercent = bandLow,
        BandHighPercent = bandHigh,
        SparkCounts = spark,
        UsualIsAssumed = usualIsAssumed
    };

    private static string Caption(AirQualityKind kind) => kind switch
    {
        AirQualityKind.Near => "Near usual",
        AirQualityKind.Above => "Above usual",
        AirQualityKind.Below => "Below usual",
        AirQualityKind.Learning => "Learning usual level",
        AirQualityKind.Warming => "Warming up",
        _ => "No signal"
    };

    private static bool IsWarming(DashboardMetricDto? metric)
    {
        if (metric is null)
            return false;
        if (metric.WarmingUp == true)
            return true;
        // A warm-up state is used only when the payload itself says so. Missing data is not warm-up.
        // Current reading quality is valid or sensorFault; neither one means the sensor is warming up.
        if (ContainsWarm(metric.Quality) || ContainsWarm(metric.Error) || ContainsWarm(metric.Status) || ContainsWarm(metric.Comparison))
            return true;
        if (ContainsWarm(ExtraString(metric, "quality", "state", "warming", "warming_up", "warmingUp", "airQualityWarmup")))
            return true;
        return ExtraTrue(metric, "warming", "warmingUp", "warming_up", "airQualityWarmup");
    }

    private static bool ExtraTrue(DashboardMetricDto metric, params string[] names)
    {
        if (metric.Extra is null)
            return false;
        foreach (var pair in metric.Extra)
        {
            if (!names.Any(name => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (pair.Value.ValueKind == JsonValueKind.True)
                return true;
        }

        return false;
    }

    private static bool ContainsWarm(string? text) =>
        text is not null && text.Contains("warm", StringComparison.OrdinalIgnoreCase);

    private static bool IsSensorFault(DashboardMetricDto metric)
    {
        var quality = First(metric.Quality, ExtraString(metric, "quality"));
        return quality is not null
            && quality.Trim().ToLowerInvariant().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal)
                is "sensorfault" or "fault";
    }

    private static bool IsStale(DashboardMetricDto metric)
    {
        var quality = First(metric.Quality, ExtraString(metric, "quality"));
        return quality is not null
            && quality.Trim().Equals("stale", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOffline(DashboardMetricDto metric)
    {
        var status = metric.Status?.Trim().ToLowerInvariant().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
        return status is "offline" or "stale" or "fault" or "sensorfault" or "nodata" or "nosignal" or "notinstalled";
    }

    private static AirQualityKind? ReadComparison(DashboardMetricDto? metric)
    {
        if (metric is null)
            return null;
        var text = First(metric.Comparison, ExtraString(metric, "classification", "level"));
        return text?.Trim().ToLowerInvariant().Replace("-", "_", StringComparison.Ordinal) switch
        {
            "near" or "near_usual" => AirQualityKind.Near,
            "above" or "above_usual" => AirQualityKind.Above,
            "below" or "below_usual" => AirQualityKind.Below,
            "learning" or "learning_baseline" or "learning_usual" => AirQualityKind.Learning,
            _ => null
        };
    }

    private static double? ReadUsual(DashboardMetricDto? metric)
    {
        if (metric?.Baseline24h is double baseline && double.IsFinite(baseline))
            return baseline;
        if (metric?.Usual is double usual)
            return usual;
        return ExtraDouble(metric, "baseline24h", "baseline", "usuallevel", "usual_level", "baselinecounts", "baseline_counts");
    }

    private static double CurrentCounts(DashboardMetricDto metric) =>
        CurrentCountsOrNull(metric) ?? metric.Value ?? 0;

    private static double? CurrentCountsOrNull(DashboardMetricDto metric)
    {
        if (metric.SmoothedValue is double smoothed && double.IsFinite(smoothed))
            return smoothed;
        var extra = ExtraDouble(metric, "smoothedValue", "smoothed_value");
        if (extra is double parsed)
            return parsed;
        return metric.Value;
    }

    private static AirQualityKind? ReadAdvisory(DashboardMetricDto? metric)
    {
        var text = First(metric?.AdvisoryState, ExtraString(metric, "advisoryState", "advisory_state"));
        return text?.Trim().ToLowerInvariant().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal) switch
        {
            "calibrating" => AirQualityKind.Learning,
            "normal" => AirQualityKind.Near,
            "elevated" => AirQualityKind.Above,
            _ => null
        };
    }

    private static (double Low, double High) ReadBand(DashboardMetricDto? metric, double? usual)
    {
        var low = metric?.UsualLow ?? ExtraDouble(metric, "nearlow", "near_low", "bandlow", "band_low");
        var high = metric?.UsualHigh ?? ExtraDouble(metric, "nearhigh", "near_high", "bandhigh", "band_high");
        var defaultBand = DefaultBand();
        if (low is null || high is null || high <= low)
            return defaultBand;

        var band = usual is > 0 && low > 200
            ? (Low: low.Value / usual.Value * 100, High: high.Value / usual.Value * 100)
            : (Low: low.Value, High: high.Value);

        return (Math.Min(defaultBand.Low, band.Low), Math.Max(defaultBand.High, band.High));
    }

    private static double? Baseline(IReadOnlyList<AirSample> samples, DateTimeOffset now)
    {
        var valid = samples.Where(sample => sample.Counts is >= 0 and <= 1023).ToList();
        if (valid.Count < Rules.MinimumBaselinePoints)
            return null;
        if (valid[^1].Time - valid[0].Time < Rules.MinimumBaselineSpan)
            return null;
        _ = now;
        return Median(valid.Select(sample => sample.Counts).ToList());
    }

    private static AirQualityKind Classify(double current, double usual, double bandLowPercent, double bandHighPercent)
    {
        var percent = current / usual * 100;
        if (percent < bandLowPercent)
            return AirQualityKind.Below;
        if (percent > bandHighPercent)
            return AirQualityKind.Above;
        return AirQualityKind.Near;
    }

    private static double Signed(double current, double usual, double? relativePercent)
    {
        if (relativePercent is double relative)
            return relative - 100;
        return (current - usual) / usual * 100;
    }

    /// <summary>
    /// Today's range is the history summary the API already computed (<c>todayMin</c> / <c>todayMax</c>).
    /// The client does not decide which samples fall on "today".
    /// </summary>
    private static (double Low, double High)? TodayPercents(double usual, double? todayMin, double? todayMax)
    {
        if (todayMin is null || todayMax is null || usual <= 0)
            return null;
        return ((todayMin.Value - usual) / usual * 100, (todayMax.Value - usual) / usual * 100);
    }

    private static double[] Sparkline(IReadOnlyList<AirSample> samples, DateTimeOffset now)
    {
        if (samples.Count == 0)
            return [];
        var recent = samples.Where(sample => sample.Time >= now - SparkWindow).ToList();
        if (recent.Count < 4)
            recent = samples.TakeLast(24).ToList();
        if (recent.Count > 24)
        {
            var step = (recent.Count - 1) / 23.0;
            var picked = new List<AirSample>();
            for (var i = 0; i < 24; i++)
                picked.Add(recent[(int)Math.Round(i * step)]);
            recent = picked;
        }

        return recent.Select(sample => sample.Counts).ToArray();
    }

    private static double Median(IReadOnlyList<double> values)
    {
        var sorted = values.OrderBy(value => value).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static string? ExtraString(DashboardMetricDto? metric, params string[] names)
    {
        if (metric?.Extra is null)
            return null;
        foreach (var pair in metric.Extra)
        {
            if (!names.Any(name => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (pair.Value.ValueKind == JsonValueKind.String)
                return pair.Value.GetString();
            if (pair.Value.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number)
                return pair.Value.ToString();
        }

        return null;
    }

    private static double? ExtraDouble(DashboardMetricDto? metric, params string[] names)
    {
        if (metric?.Extra is null)
            return null;
        foreach (var pair in metric.Extra)
        {
            if (!names.Any(name => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (pair.Value.ValueKind == JsonValueKind.Number && pair.Value.TryGetDouble(out var number))
                return number;
            if (pair.Value.ValueKind == JsonValueKind.String && double.TryParse(pair.Value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }

        return null;
    }

    public static double? HistoryUsual(HistoryResponse? history)
    {
        var extra = history?.Summary?.Extra;
        if (extra is null)
            return null;
        foreach (var name in new[] { "usual", "baseline", "usualLevel", "baselineCounts" })
        {
            var pair = extra.FirstOrDefault(item => item.Key.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (pair.Value.ValueKind == JsonValueKind.Number && pair.Value.TryGetDouble(out var number))
                return number;
        }

        return null;
    }

    private static string? First(params string?[] values) => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
