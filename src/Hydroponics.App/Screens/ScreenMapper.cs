using System.Globalization;
using System.Text.Json;
using Hydroponics.App.Controls;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;

namespace Hydroponics.App.Screens;

/// <summary>
/// Maps UI-contract payloads onto the screen view-models. Temperatures become °F here.
/// <c>displayUnit</c> is ignored when it says C. Home targets use the fruiting lights-on range.
/// </summary>
public static class ScreenMapper
{
    private static readonly string[] InstalledProfileKeys =
    [
        "air_temp_day_c", "air_temp_night_c", "rh_day_pct", "rh_night_pct", "vpd_day_kpa", "ph"
    ];

    private static readonly (string Key, string Name)[] ProfileRows =
    [
        ("air_temp_day_c", "Air temp · day"),
        ("air_temp_night_c", "Air temp · night"),
        ("rh_day_pct", "Humidity · day"),
        ("rh_night_pct", "Humidity · night"),
        ("vpd_day_kpa", "VPD · day"),
        ("ph", "pH"),
        ("ec_ms_cm", "EC"),
        ("solution_temp_c", "Solution temp"),
        ("co2_ppm", "CO₂"),
        ("reservoir_level_pct", "Reservoir"),
        ("dli_mol", "DLI")
    ];

    public static void ApplyDashboard(
        DashboardResponse dash,
        HomeViewModel home,
        ControlsViewModel controls,
        AlarmsViewModel alarms,
        TopBarViewModel chrome,
        SystemViewModel system,
        ProfileEditorViewModel profiles,
        IReadOnlyDictionary<Guid, ActuatorCycleDto>? liveCycles = null,
        IServerClock? clock = null)
    {
        ApplyMetrics(dash, home);
        ApplyActuators(dash, home, controls, liveCycles, clock);
        ApplyStartup(dash, home, controls);
        ApplyBanner(dash, home);
        ApplyAlarms(dash, alarms, clock);

        var crop = dash.ActiveAlerts.Count(alert => IsOpen(alert) && alert.Severity is "warning" or "critical");
        home.ActiveAlarmCount = crop;
        home.HasActiveAlarms = crop > 0;
        system.ActiveAlarmCount = crop;
        system.HasActiveAlarms = crop > 0;
        profiles.ActiveAlarmCount = crop;
        profiles.HasActiveAlarms = crop > 0;
        chrome.AlarmCount = crop;
        chrome.HasAlarms = crop > 0;
        alarms.ActiveCount = crop;

        if (!string.IsNullOrWhiteSpace(dash.ServerVersion))
            system.ApplyServerVersion(dash.ServerVersion);
        system.ApplyDashboardHardware(dash);

        home.StageText = "Fruiting";
        home.DayNightText = dash.DayPhase == "night" ? "Night" : "Day";
        home.OverallStatusText = dash.OverallStatusText ?? "";
        var normal = dash.Startup?.State is null or "normal";
        home.IsAllOk = normal && dash.OverallStatus == "ok";
        home.OverallIsWarning = normal && dash.OverallStatus == "warning";
        home.OverallIsCritical = normal && dash.OverallStatus == "critical";
    }

    public static void ApplyProfile(ProfileDocument profile, ProfileEditorViewModel editor, string? selectedKey)
    {
        editor.StageName = string.IsNullOrWhiteSpace(profile.ShortName) ? "Fruiting" : profile.ShortName;
        editor.IsFruiting = true;
        editor.Parameters.Clear();
        var byKey = profile.Setpoints.ToDictionary(item => item.Key, StringComparer.Ordinal);
        foreach (var (key, name) in ProfileRows)
        {
            if (!byKey.TryGetValue(key, out var setpoint))
                continue;
            var installed = InstalledProfileKeys.Contains(key);
            editor.Parameters.Add(new ProfileParamViewModel
            {
                Key = key,
                Name = name,
                Summary = installed ? Summary(setpoint) : "",
                Basis = BasisFromBadge(setpoint.BasisBadge),
                IsInstalled = installed
            });
        }

        editor.Parameters.Add(new ProfileParamViewModel
        {
            Key = AirQualityReading.MetricName,
            Name = "Air quality",
            Summary = "Compared with usual level · no targets",
            IsInstalled = true,
            HasTargets = false
        });

        var pick = editor.Parameters.FirstOrDefault(item => item.Key == selectedKey) ?? editor.Parameters.FirstOrDefault();
        if (pick is null)
            return;
        if (!pick.HasTargets)
            ShowAirQualityParameter(editor, pick);
        else
            ShowParameter(editor, pick, byKey[pick.Key]);
    }

    public static void ShowAirQualityParameter(ProfileEditorViewModel editor, ProfileParamViewModel row)
    {
        foreach (var item in editor.Parameters)
            item.IsSelected = item == row;
        editor.SelectedName = row.Name;
        editor.SelectedHasTargets = false;
        editor.SelectedNotInstalled = false;
        editor.SelectedIsSource = false;
        editor.SelectedIsEj = false;
        editor.SelectedApplies = "Compared with usual level · no targets";
        editor.SelectedDynamics = "";
        editor.SelectedWarnAlarmText = "";
        editor.SelectedCritAlarmText = "";
    }

    public static void ShowParameter(ProfileEditorViewModel editor, ProfileParamViewModel row, SetpointDto setpoint)
    {
        foreach (var item in editor.Parameters)
            item.IsSelected = item == row;

        var temperature = IsTemperatureUnit(setpoint.Unit);
        editor.SelectedName = row.Name;
        var phase = setpoint.Applies switch
        {
            "night" => "Lights off",
            "day" => "Lights on",
            _ => "Always"
        };
        editor.SelectedApplies = temperature ? $"{phase} · stored in °C, shown in °F" : phase;
        editor.SelectedBasis = row.Basis;
        editor.SelectedIsEj = row.IsEj;
        editor.SelectedIsSource = row.IsSource;
        editor.SelectedBasisText = row.BasisText;
        editor.SelectedNotInstalled = !row.IsInstalled;
        editor.SelectedHasTargets = true;
        editor.SelectedBasisNote = setpoint.Notes ?? "";
        editor.SelectedSources = setpoint.Sources.Count == 0 ? "" : string.Join("\n", setpoint.Sources);
        editor.SelectedDynamics = Dynamics(setpoint, temperature);
        editor.SelectedWarnAlarmText = string.IsNullOrWhiteSpace(setpoint.AlarmWhenWarning)
            ? AlarmLine("Warning", setpoint, temperature, setpoint.WarnLow, setpoint.WarnHigh)
            : setpoint.AlarmWhenWarning;
        editor.SelectedCritAlarmText = string.IsNullOrWhiteSpace(setpoint.AlarmWhenCritical)
            ? AlarmLine("Critical", setpoint, temperature, setpoint.CritLow, setpoint.CritHigh)
            : setpoint.AlarmWhenCritical;

        var (step, decimals, unit) = StepFor(setpoint, temperature);
        editor.Target.Configure("Target", unit, step, decimals, Display(setpoint.Target, temperature));
        editor.RangeLow.Configure("Range low", unit, step, decimals, Display(setpoint.RangeLow, temperature));
        editor.RangeHigh.Configure("Range high", unit, step, decimals, Display(setpoint.RangeHigh, temperature));
        editor.WarnLow.Configure("Warning low", unit, step, decimals, Display(setpoint.WarnLow, temperature));
        editor.WarnHigh.Configure("Warning high", unit, step, decimals, Display(setpoint.WarnHigh, temperature));
        editor.CritLow.Configure("Critical low", unit, step, decimals, Display(setpoint.CritLow, temperature));
        editor.CritHigh.Configure("Critical high", unit, step, decimals, Display(setpoint.CritHigh, temperature));
    }

    public static SetpointWrite ToWrite(SetpointDto source, ProfileEditorViewModel editor)
    {
        var temperature = IsTemperatureUnit(source.Unit);
        double? Store(StepperFieldViewModel field) =>
            field.IsUnbounded ? null : temperature ? TemperatureConverter.ToCelsius(field.Value) : field.Value;

        return new SetpointWrite
        {
            Key = source.Key,
            Target = Store(editor.Target),
            RangeLow = Store(editor.RangeLow),
            RangeHigh = Store(editor.RangeHigh),
            WarnLow = Store(editor.WarnLow),
            WarnHigh = Store(editor.WarnHigh),
            CritLow = Store(editor.CritLow),
            CritHigh = Store(editor.CritHigh),
            Hysteresis = source.Hysteresis,
            PersistenceSeconds = source.PersistenceSeconds,
            CriticalPersistenceSeconds = source.CriticalPersistenceSeconds
        };
    }

    public static void ApplyHomeHistory(HistoryResponse history, MetricViewModel metric)
    {
        var temperature = history.Metric is "temperature" or "solutionTemperature";
        double Show(double value) => temperature ? TemperatureConverter.ToFahrenheit(value) : value;
        var values = history.Points
            .OrderBy(point => point.Time)
            .Select(point => point.Value ?? point.Average)
            .Where(value => value is double reading && double.IsFinite(reading))
            .Select(value => Show(value!.Value))
            .ToArray();
        if (values.Length < 2)
        {
            metric.HistoryValues = [];
            metric.HistoryAxisMin = null;
            metric.HistoryAxisMax = null;
            return;
        }

        var low = values.Min();
        var high = values.Max();
        var padding = Math.Max((high - low) * 0.12, Math.Abs(high) * 0.02);
        metric.HistoryValues = values;
        metric.HistoryAxisMin = low - padding;
        metric.HistoryAxisMax = high + padding;
    }

    public static void ApplyHistory(HistoryResponse history, TrendsViewModel trends, IServerClock? clock = null)
    {
        if (AirQualityReading.IsName(history.Metric))
        {
            ApplyAirTrend(trends, null, history, clock?.DisplayNow ?? DateTimeOffset.Now);
            return;
        }

        var temperature = history.Metric is "temperature" or "solutionTemperature";
        double Show(double value) => temperature ? TemperatureConverter.ToFahrenheit(value) : value;
        var points = history.Points
            .Select(point => (Point: point, DisplayTime: Display(point.Time, clock), Reading: point.Value ?? point.Average))
            .Where(item => item.Reading is double reading && double.IsFinite(reading))
            .OrderBy(item => item.DisplayTime)
            .ToList();
        var series = points.Select(item => Show(item.Reading!.Value)).ToArray();
        var from = Display(history.From ?? points.FirstOrDefault().Point?.Time ?? DateTimeOffset.UtcNow, clock);
        var to = Display(history.To ?? points.LastOrDefault().Point?.Time ?? from, clock);
        if (to <= from)
            to = from.AddHours(history.Range is "7d" ? 24 * 7 : history.Range is "30d" ? 24 * 30 : 24);
        var span = Math.Max(1, (to - from).TotalSeconds);
        double Fraction(DateTimeOffset time) => Math.Clamp((Display(time, clock) - from).TotalSeconds / span, 0, 1);
        var fractions = points.Select(item => Fraction(item.DisplayTime)).ToArray();

        var day = history.Bands.LastOrDefault(item => item.Phase is "day" or "always") ?? history.Bands.FirstOrDefault(item => item.Phase != "night");
        var night = history.Bands.FirstOrDefault(item => item.Phase == "night");
        var unit = UnitLabel(history.Metric, temperature);
        var axis = history.Metric == "humidity"
            ? (Min: 10d, Max: 90d)
            : Axis(history.Metric, series, day?.RangeLow, day?.RangeHigh, night?.RangeLow, night?.RangeHigh, temperature);
        var warn = day?.WarnHigh;
        var marker = -1;
        if (warn is not null)
        {
            var shown = Show(warn.Value);
            for (var i = 1; i < series.Length; i++)
            {
                if (series[i - 1] < shown && series[i] >= shown && i > series.Length / 2)
                    marker = i;
            }
        }

        string BandText(double? low, double? high, string prefix) =>
            low is null || high is null
                ? ""
                : $"{prefix} {FormatNumber(Show(low.Value), history.Metric)}–{FormatNumber(Show(high.Value), history.Metric)} {unit}".Trim();

        var summary = history.Summary;
        var now = summary?.Now is double current ? FormatNumber(Show(current), history.Metric) : "—";
        var min = summary?.TodayMin ?? summary?.Min;
        var max = summary?.TodayMax ?? summary?.Max;
        var minMax = min is null || max is null
            ? "—"
            : $"{FormatNumber(Show(min.Value), history.Metric)} / {FormatNumber(Show(max.Value), history.Metric)} {unit}".Trim();
        var hoursInTarget = summary?.TimeInTargetHours.ToString("0", CultureInfo.InvariantCulture) ?? "0";
        var inTarget = summary is null
            ? "—"
            : summary.TotalHours is double totalHours
                ? $"{hoursInTarget} of {totalHours.ToString("0", CultureInfo.InvariantCulture)} h"
                : history.Range is "7d" or "30d"
                    ? $"{hoursInTarget} h"
                    : $"{hoursInTarget} of 24 h";

        trends.Show(
            history.Metric,
            $"{Title(history.Metric)} · {(history.Bucket == "day" ? "daily" : "hourly")} averages",
            history.SensorInstalled,
            now,
            unit,
            minMax,
            inTarget,
            new TrendPlot
            {
                Values = series,
                Fractions = fractions,
                GapFraction = GapFraction(history, from, to),
                AxisMin = axis.Min,
                AxisMax = axis.Max,
                HasDayBand = day?.RangeLow is not null && day.RangeHigh is not null,
                DayLow = day?.RangeLow is double low ? Show(low) : 0,
                DayHigh = day?.RangeHigh is double high ? Show(high) : 0,
                 HasNightBand = history.Range != "30d" && night?.RangeLow is not null && night.RangeHigh is not null,
                NightLow = night?.RangeLow is double nightLow ? Show(nightLow) : 0,
                NightHigh = night?.RangeHigh is double nightHigh ? Show(nightHigh) : 0,
                 Nights = history.Range == "30d"
                     ? []
                     : Spans(history.Bands.Where(item => item.Phase == "night").Select(item => (item.FromUtc, item.ToUtc)), Fraction),
                Pumps = Spans(history.ActuatorRuns.Select(item => (item.OnFromUtc, item.ToUtc)), Fraction),
                Marker = marker,
                SeriesColor = history.Metric switch
                {
                    "temperature" or "solutionTemperature" => "#FF9F5A",
                    "vpd" => "#E39BD0",
                    "ph" => "#C79BFF",
                    "ec" => "#5AD1C4",
                    _ => "#64D2FF"
                },
                DayBandText = BandText(day?.RangeLow, day?.RangeHigh, "Day target"),
                NightBandText = BandText(night?.RangeLow, night?.RangeHigh, "Night"),
                 XLabels = HistoryLabels(history.Range ?? "24h", from, to)
            });
    }

    private static string[] HistoryLabels(string range, DateTimeOffset from, DateTimeOffset to)
    {
        var labels = new string[5];
        for (var i = 0; i < labels.Length; i++)
        {
            var time = from + (to - from) * (i / 4d);
            labels[i] = range switch
            {
                "30d" or "7d" => time.ToString(i == 4 ? "MMM d" : "MMM d", CultureInfo.InvariantCulture),
                _ => time.ToString(i == 4 ? "h:mm tt" : "h tt", CultureInfo.InvariantCulture)
            };
        }

        labels[^1] = "Now";
        return labels;
    }

    public static DashboardMetricDto? AirMetric(DashboardResponse dash) =>
        dash.Metrics.FirstOrDefault(metric => AirQualityReading.IsName(metric.Metric));

    /// <summary>
    /// Prefers a live reading from GET /api/readings/current when it carries a count or a sensor fault.
    /// A not-installed placeholder does not erase a dashboard value. Usual-level fields are left untouched.
    /// </summary>
    public static DashboardMetricDto? CombineAir(DashboardMetricDto? dashboard, CurrentReadings? readings)
    {
        var live = LiveAirMetric(readings);
        if (live is null)
            return dashboard;
        if (dashboard is null)
            return live;

        dashboard.Value = live.Value;
        dashboard.Unit = live.Unit ?? dashboard.Unit;
        dashboard.Quality = live.Quality;
        dashboard.RecordedAt = live.RecordedAt ?? dashboard.RecordedAt;
        dashboard.Installed = live.Installed;
        dashboard.Status = live.Status;
        return dashboard;
    }

    private static DashboardMetricDto? LiveAirMetric(CurrentReadings? readings)
    {
        var live = readings?.Metrics.FirstOrDefault(item => item.Metric == MetricId.AirQuality);
        if (live is null)
            return null;
        if (live.SourceQuality is not null && live.SourceQuality.Contains("warm", StringComparison.OrdinalIgnoreCase))
        {
            return new DashboardMetricDto
            {
                Metric = AirQualityReading.MetricName,
                Value = null,
                Unit = "counts",
                RecordedAt = live.SampledAt,
                Quality = live.SourceQuality,
                WarmingUp = true,
                Installed = true,
                Status = "warming"
            };
        }

        if (live.Value is null && live.Quality is ReadingQuality.NotInstalled or ReadingQuality.NoData)
            return null;

        var fault = live.Quality is ReadingQuality.Fault;
        var unreliable = fault || live.Quality is ReadingQuality.Stale or ReadingQuality.NotInstalled || live.Value is null;
        return new DashboardMetricDto
        {
            Metric = AirQualityReading.MetricName,
            Value = unreliable ? null : live.Value,
            Unit = string.IsNullOrWhiteSpace(live.Unit) || live.Unit == "index" ? "counts" : live.Unit,
            RecordedAt = live.SampledAt,
            Quality = fault ? "sensorFault" : unreliable ? live.Quality.ToString() : "valid",
            Installed = !unreliable,
            Status = fault ? "fault" : live.Quality is ReadingQuality.Stale ? "stale" : unreliable ? "noData" : "ok"
        };
    }

    /// <summary>Updates Home metric tiles from a SignalR <c>ReadingsReceived</c> payload. Temperatures arrive in Celsius.</summary>
    public static void ApplyLiveReadings(CurrentReadings readings, HomeViewModel home)
    {
        foreach (var reading in readings.Metrics)
        {
            var tile = reading.Metric switch
            {
                MetricId.Temperature => home.Temperature,
                MetricId.Humidity => home.Humidity,
                MetricId.Vpd => home.Vpd,
                MetricId.Ph => home.Ph,
                _ => null
            };
            if (tile is null)
                continue;
            if (!reading.Installed || reading.Quality is ReadingQuality.NotInstalled)
            {
                tile.IsInstalled = false;
                tile.ValueText = "—";
                tile.IsOk = false;
                tile.IsWarning = false;
                tile.IsCritical = false;
                tile.IsOffline = false;
                tile.StatusText = "";
                continue;
            }

            tile.IsInstalled = true;
            if (reading.Quality is ReadingQuality.Stale or ReadingQuality.NoData or ReadingQuality.Fault || reading.Value is not double value)
            {
                tile.ValueText = "—";
                tile.IsOk = false;
                tile.IsWarning = false;
                tile.IsCritical = false;
                tile.IsOffline = true;
                tile.StatusText = reading.Quality is ReadingQuality.Fault ? "FAULT" : "OFFLINE";
                continue;
            }

            var temperature = reading.Metric == MetricId.Temperature;
            tile.ValueText = FormatNumber(temperature ? TemperatureConverter.ToFahrenheit(value) : value, MetricKey(reading.Metric));
            tile.IsOffline = false;
        }
    }

    private static string MetricKey(MetricId metric) => metric switch
    {
        MetricId.Temperature => "temperature",
        MetricId.Humidity => "humidity",
        MetricId.Vpd => "vpd",
        MetricId.Ph => "ph",
        _ => metric.ToString().ToLowerInvariant()
    };

    public static void ApplyAirQuality(HomeViewModel home, DashboardMetricDto? metric, IReadOnlyList<AirSample> samples, DateTimeOffset now, HistoryResponse? history = null)
    {
        if (metric is not null && metric.Usual is null && AirQualityReading.HistoryUsual(history) is double baseline)
            metric.Usual = baseline;
        home.Air.Apply(AirQualityReading.Assess(metric, samples, now, history?.Summary?.TodayMin, history?.Summary?.TodayMax));
    }

    public static void ApplyAirTrend(TrendsViewModel trends, DashboardMetricDto? metric, HistoryResponse history, DateTimeOffset now)
    {
        var samples = AirQualityReading.Samples(history);
        if (metric is not null && metric.Usual is null && AirQualityReading.HistoryUsual(history) is double baseline)
            metric.Usual = baseline;
        var assessment = AirQualityReading.Assess(metric, samples, now, history.Summary?.TodayMin, history.Summary?.TodayMax);
        var grain = history.Bucket == "day" || history.Range == "30d" ? "daily" : "hourly";
        var learning = assessment.Kind == AirQualityKind.Learning;
        var relative = assessment.PlotsRelative && !learning;
        var values = relative
            ? samples.Select(sample => sample.Counts / assessment.UsualCounts!.Value * 100).ToArray()
            : samples.Select(sample => sample.Counts).ToArray();
        var sampleTimes = samples.Select(sample => sample.Time).ToArray();
        if (values.Length == 0 && assessment.CurrentCounts is double current && assessment.Kind is AirQualityKind.Near or AirQualityKind.Above or AirQualityKind.Below or AirQualityKind.Learning)
        {
            values = relative ? [current / assessment.UsualCounts!.Value * 100] : [current];
            sampleTimes = [history.To ?? now];
        }

        double min;
        double max;
        if (relative)
        {
            var dataMin = values.Length == 0 ? 90 : values.Min();
            var dataMax = values.Length == 0 ? 110 : values.Max();
            min = Math.Min(70, Math.Floor(dataMin / 10) * 10);
            max = Math.Max(140, Math.Ceiling(dataMax / 10) * 10);
        }
        else if (values.Length == 0)
        {
            min = 0;
            max = 1023;
        }
        else
        {
            var pad = Math.Max(10, (values.Max() - values.Min()) * 0.2);
            min = Math.Floor((values.Min() - pad) / 10) * 10;
            max = Math.Ceiling((values.Max() + pad) / 10) * 10;
            if (max <= min)
                max = min + 10;
        }

        var title = assessment.Kind switch
        {
            AirQualityKind.Learning => $"Air quality · {grain} averages · learning usual level",
            AirQualityKind.Near or AirQualityKind.Above or AirQualityKind.Below when relative => $"Air quality · {grain} averages · vs usual",
            _ => $"Air quality · {grain} averages"
        };
        var from = history.From ?? (sampleTimes.Length > 0 ? sampleTimes[0] : now.AddHours(-24));
        var to = history.To ?? (sampleTimes.Length > 0 ? sampleTimes[^1] : now);
        if (to <= from)
            to = from.AddHours(24);
        var span = Math.Max(1, (to - from).TotalSeconds);
        double Fraction(DateTimeOffset time) => Math.Clamp((time - from).TotalSeconds / span, 0, 1);

        trends.Show(
            AirQualityReading.MetricName,
            title,
            true,
            "—",
            "",
            "—",
            "—",
            new TrendPlot
            {
                Values = values,
                Fractions = sampleTimes.Select(Fraction).ToArray(),
                GapFraction = GapFraction(history, from, to),
                AxisMin = min,
                AxisMax = max,
                IsRelative = relative,
                HasUsual = relative,
                UsualLow = assessment.BandLowPercent,
                UsualHigh = assessment.BandHighPercent,
                Nights = Spans(history.Bands.Where(item => item.Phase == "night").Select(item => (item.FromUtc, item.ToUtc)), Fraction),
                Pumps = Spans(history.ActuatorRuns.Select(item => (item.OnFromUtc, item.ToUtc)), Fraction),
                SeriesColor = "#A3D977",
                XLabels = history.Range switch
                {
                    "7d" => ["6d", "4d", "2d", "1d", "Now"],
                    "30d" => ["4w", "3w", "2w", "1w", "Now"],
                    _ => ["12 AM", "6 AM", "12 PM", "6 PM", "Now"]
                }
            });
        trends.AirNowText = assessment.Caption;
        trends.AirNowAbove = assessment.Kind == AirQualityKind.Above;
        trends.AirNowMuted = assessment.Kind is AirQualityKind.Warming or AirQualityKind.Learning;
        trends.AirNowOffline = assessment.Kind == AirQualityKind.NoSignal;
        trends.AirHasUsual = relative;
        trends.AirVsText = assessment.SignedPercent is double signed ? AirQualityReading.FormatSigned(signed) : "—";
        trends.AirRangeText = assessment.TodayLowPercent is double low && assessment.TodayHighPercent is double high
            ? AirQualityReading.FormatRange(low, high)
            : "—";
        trends.AirRawText = assessment.Kind is AirQualityKind.Warming or AirQualityKind.NoSignal
            ? "—"
            : AirQualityReading.FormatCounts(assessment.CurrentCounts);
        trends.EmptyText = values.Length < 2 ? assessment.Caption : "";
        trends.ChartInstalled = true;
    }

    /// <summary>
    /// Copies each day's backend status. It does not derive a status from alarms.
    /// within, warning, critical, and noData become G, W, C, and N.
    /// </summary>
    public static string Letters(IReadOnlyList<DayStatusDto> days, int length = 14)
    {
        var text = new string(days.Select(day => day.Status switch
        {
            "within" => 'G',
            "warning" => 'W',
            "critical" => 'C',
            _ => 'N'
        }).ToArray());
        if (text.Length < length)
            text = text.PadLeft(length, 'N');
        if (text.Length > length)
            text = text[^length..];
        return text;
    }

    private static void ApplyMetrics(DashboardResponse dash, HomeViewModel home)
    {
        foreach (var metric in dash.Metrics)
        {
            var tile = Tile(home, metric.Metric);
            if (tile is null)
                continue;
            if (!metric.Installed || metric.Status == "notInstalled")
            {
                tile.IsInstalled = false;
                tile.DayHistory = Letters(metric.Days);
                continue;
            }

            tile.IsInstalled = true;
            var temperature = metric.Metric is "temperature" or "solutionTemperature" || metric.Unit is "C" or "degC";
            var low = temperature ? metric.LightsOnRangeLow ?? metric.RangeLow : metric.RangeLow;
            var high = temperature ? metric.LightsOnRangeHigh ?? metric.RangeHigh : metric.RangeHigh;
            tile.DayHistory = Letters(metric.Days);
            tile.TargetText = RangeText(low, high, metric.Metric, temperature);
            tile.UnitText = UnitLabel(metric.Metric, temperature);
            tile.IsOk = metric.Status == "ok";
            tile.IsWarning = metric.Status is "low" or "high";
            tile.IsCritical = metric.Status == "critical";
            tile.IsOffline = metric.Status is "noData" or "offline" or "fault";
            tile.WarningLowActive = metric.Status == "low" || metric.Direction == "low";
            tile.WarningHighActive = metric.Status == "high" || metric.Direction == "high";
            tile.StatusText = metric.Status switch
            {
                "ok" => "OK",
                "low" => "LOW",
                "high" => "HIGH",
                "critical" => "CRITICAL",
                "offline" => "OFFLINE",
                "fault" => "FAULT",
                "noData" => "NO DATA",
                _ => metric.Status?.ToUpperInvariant() ?? ""
            };
            tile.ValueText = metric.Value is null || metric.Status == "noData"
                ? "—"
                : FormatNumber(temperature ? TemperatureConverter.ToFahrenheit(metric.Value.Value) : metric.Value.Value, metric.Metric);
            if (metric.Value is double value && low is double lo && high is double hi && hi > lo)
                tile.BandPosition = Math.Clamp((value - lo) / (hi - lo), 0, 1);
        }
    }

    public static void ApplyActuatorPayload(ActuatorDto actuator, HomeViewModel home, ControlsViewModel controls, IServerClock? clock = null)
    {
        var pair = ActuatorKinds.Canonical(actuator.Kind) switch
        {
            ActuatorKinds.Light => (home.Lights, controls.Lights),
            ActuatorKinds.Pump => (home.Pumps, controls.Pumps),
            ActuatorKinds.Fan => (home.Fans, controls.Fans),
            ActuatorKinds.Exhaust => (home.Exhaust, controls.Exhaust),
            _ => default
        };
        if (pair.Item1 is null)
            return;
        ApplyDevice(pair.Item1, pair.Item2, actuator, null, clock);
        controls.RefreshSelectionText();
    }

    private static void ApplyActuators(
        DashboardResponse dash,
        HomeViewModel home,
        ControlsViewModel controls,
        IReadOnlyDictionary<Guid, ActuatorCycleDto>? liveCycles,
        IServerClock? clock)
    {
        ApplyDevice(home.Lights, controls.Lights, Find(dash, ActuatorKinds.Light), liveCycles, clock);
        ApplyDevice(home.Pumps, controls.Pumps, Find(dash, ActuatorKinds.Pump), liveCycles, clock);
        ApplyDevice(home.Fans, controls.Fans, Find(dash, ActuatorKinds.Fan), liveCycles, clock);
        ApplyDevice(home.Exhaust, controls.Exhaust, Find(dash, ActuatorKinds.Exhaust), liveCycles, clock);
        controls.RefreshSelectionText();
    }

    private static void ApplyDevice(
        DeviceViewModel home,
        DeviceCardViewModel card,
        ActuatorDto? actuator,
        IReadOnlyDictionary<Guid, ActuatorCycleDto>? liveCycles,
        IServerClock? clock)
    {
        if (actuator is null)
            return;
        var cycle = actuator.Cycle;
        if (cycle is null && liveCycles is not null && liveCycles.TryGetValue(actuator.Id, out var remembered))
            cycle = remembered;
        var until = actuator.Override?.UntilAuto == true;
        var remaining = actuator.Override?.RemainingSeconds;
        var manual = actuator.Mode == "manual";
        home.IsOn = actuator.On;
        home.IsManual = manual;
        if (actuator.Held)
            home.StateText = "Held off";
        else if (manual)
            home.StateText = actuator.On ? "On" : "Off";
        else if (cycle is not null && !actuator.On)
            home.StateText = NextChange(cycle.RemainingSeconds);
        else if (cycle is null && Countdown(actuator.Timer) is int timerSeconds && !actuator.On)
            home.StateText = NextChange(timerSeconds);
        else if (cycle is null)
            home.StateText = actuator.On ? "On" : actuator.Reason ?? "Off";
        else
            home.StateText = "On";
        home.ModeText = !manual ? "AUTO" : until ? "Until Auto" : remaining is int seconds ? $"MANUAL {Minutes(seconds)}m" : "MANUAL";
        card.IsOn = actuator.On;
        card.IsManual = manual;
        card.StateText = ControlsStateText(actuator.On, manual, actuator.Held);
        card.ModeText = home.ModeText;
        card.UntilAuto = until;
        card.RemainingSeconds = until ? null : remaining;
        card.OverrideMinutes = until || remaining is null ? null : Minutes(remaining.Value);
        card.ReturnAtText = actuator.Override?.EndsAt is DateTimeOffset ends
            ? Display(ends, clock).ToString("h:mm tt", CultureInfo.InvariantCulture)
            : null;
    }

    private static string ControlsStateText(bool on, bool manual, bool held)
    {
        if (held)
            return "Held off";
        var power = on ? "On" : "Off";
        var mode = manual ? "Manual" : "Auto";
        return $"{power} · {mode}";
    }

    private static int? Countdown(TimerDto? timer)
    {
        if (timer is null || timer.Kind is not ("cycle" or "oneShot"))
            return null;
        return timer.PhaseRemainingSeconds ?? timer.RemainingSeconds;
    }

    private static string NextChange(int seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"Next {(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"Next {span.Minutes}:{span.Seconds:00}");
    }

    private static void ApplyStartup(DashboardResponse dash, HomeViewModel home, ControlsViewModel controls)
    {
        var state = dash.Startup?.State ?? "normal";
        var title = string.IsNullOrWhiteSpace(dash.Startup?.Title)
            ? state == "held" ? "Pump held off" : "Starting up"
            : dash.Startup!.Title!;
        home.IsStartingUp = state == "starting";
        home.PumpHeldOff = state == "held";
        home.StartupTitle = state == "starting" ? title : dash.Startup?.Title ?? "";
        home.StartupDetail = HoldText(dash, dash.Startup?.Detail, "");
        home.PumpHeldReason = state == "held" ? title : "";
        controls.IsStartingUp = state == "starting";
        controls.PumpHeldOff = state == "held";
        if (state is "starting" or "held")
        {
            controls.BannerTitle = state == "held" ? title : home.StartupTitle;
            controls.BannerDetail = home.StartupDetail;
        }

        controls.StartupRows.Clear();
        if (state is not ("starting" or "held"))
            return;

        foreach (var actuator in new[] { Find(dash, ActuatorKinds.Pump), Find(dash, ActuatorKinds.Light), Find(dash, ActuatorKinds.Fan), Find(dash, ActuatorKinds.Exhaust) })
        {
            if (actuator is null)
                continue;
            var heldRow = actuator.Held || (state == "held" && ActuatorKinds.Matches(actuator.Kind, ActuatorKinds.Pump));
            var detail = heldRow
                ? HoldText(dash, actuator.HeldReason ?? dash.Startup?.HeldReason ?? dash.Startup?.Detail, "Pump held off")
                : actuator.Mode == "manual" ? "MANUAL" : "AUTO";
            controls.StartupRows.Add(Row(
                DeviceName(actuator),
                actuator.Kind,
                heldRow ? "Held off" : actuator.On ? "On" : "Off",
                detail,
                !heldRow && actuator.On,
                heldRow,
                heldRow));
        }
    }

    private static string DeviceName(ActuatorDto actuator) =>
        string.IsNullOrWhiteSpace(actuator.Name)
            ? actuator.Kind switch
            {
                "pump" => "Irrigation pump",
                "light" => "Lights",
                "fan" => "Circulation fan",
                "exhaust" => "Exhaust fan",
                _ => actuator.Kind
            }
            : actuator.Name;

    private static bool MentionsMissingReservoir(DashboardResponse dash, string text) =>
        text.Contains("reservoir", StringComparison.OrdinalIgnoreCase)
        && !dash.Metrics.Any(metric => metric.Metric is "reservoirLevel" or "reservoir" && metric.Installed);

    private static string HoldText(DashboardResponse dash, string? text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        if (MentionsMissingReservoir(dash, text))
            return "Pump held off: low-low cutoff";
        return text;
    }

    private static StartupRowViewModel Row(string name, string glyph, string state, string detail, bool on, bool warning, bool held) => new()
    {
        Name = name,
        Glyph = glyph,
        StateText = state,
        Detail = detail,
        IsOn = on,
        IsWarning = warning,
        IsHeld = held
    };

    private static void ApplyBanner(DashboardResponse dash, HomeViewModel home)
    {
        var open = dash.ActiveAlerts.Where(IsOpen).ToList();
        if (open.Count == 0)
        {
            ClearBanner(home);
            return;
        }

        var banner = dash.Banner;
        var bannerAlert = banner?.AlertId is long alertId
            ? dash.ActiveAlerts.FirstOrDefault(alert => alert.Id == alertId)
            : null;
        if (banner is not null && (bannerAlert is null || IsOpen(bannerAlert)))
        {
            ShowBanner(home, banner.Severity, banner.Title, banner.Detail, banner.MoreCount);
            return;
        }

        var chosen = open
            .OrderByDescending(SeverityRank)
            .ThenByDescending(alert => alert.CreatedAt)
            .First();
        ShowBanner(home, chosen.Severity, chosen.Title ?? chosen.Message, chosen.Detail ?? chosen.Message, open.Count - 1);
    }

    private static void ShowBanner(HomeViewModel home, string? severity, string? title, string? detail, int moreCount)
    {
        home.BannerIsWarning = severity == "warning";
        home.BannerIsCritical = severity == "critical";
        home.BannerIsFault = severity is "fault" or "sensorFault";
        home.BannerIsMaintenance = severity == "maintenance";
        home.BannerTitle = title ?? "";
        home.BannerDetail = detail ?? "";
        home.HasMoreAlarms = moreCount > 0;
        home.MoreAlarmsText = moreCount > 0 ? $"+{moreCount} more" : "";
    }

    private static void ClearBanner(HomeViewModel home) => ShowBanner(home, null, "", "", 0);

    private static void ApplyAlarms(DashboardResponse dash, AlarmsViewModel alarms, IServerClock? clock) =>
        alarms.SetRows(dash.ActiveAlerts.Where(IsOpen).Select(alert => ToAlarmRow(alert, clock)));

    public static void ApplyAlarmHistory(AlarmsViewModel alarms, IEnumerable<AlertDto> alerts, IServerClock? clock = null) =>
        alarms.SetHistory(alerts
            .Where(alert => alert.AcknowledgedAt is not null || alert.ClearedAt is not null || !alert.Active)
            .GroupBy(alert => alert.Id)
            .Select(group => group.OrderByDescending(HistoryTime).First())
            .OrderByDescending(HistoryTime)
            .Select(alert => ToAlarmRow(alert, clock)));

    public static IReadOnlyList<AlarmRowViewModel> MapAcknowledgedAlertHistory(IEnumerable<AlertDto> alerts, IServerClock? clock = null) =>
        alerts
            .Where(alert => alert.AcknowledgedAt is not null)
            .GroupBy(alert => alert.Id)
            .Select(group => group.OrderByDescending(HistoryTime).First())
            .OrderByDescending(HistoryTime)
            .Select(alert => ToAlarmRow(alert, clock))
            .ToList();

    private static AlarmRowViewModel ToAlarmRow(AlertDto alert, IServerClock? clock)
    {
        var kind = alert.Category switch
        {
            "sensorFault" => "fault",
            "maintenance" => "maintenance",
            "crop" => "crop",
            _ => alert.Category
        };
        return new AlarmRowViewModel
        {
            Id = alert.Id.ToString(CultureInfo.InvariantCulture),
            Kind = kind,
            SeverityText = alert.Severity switch
            {
                "critical" => "CRITICAL",
                "warning" => "WARNING",
                "sensorFault" => "SENSOR FAULT",
                "maintenance" => "MAINTENANCE",
                "info" => "INFO",
                _ => alert.Severity.ToUpperInvariant()
            },
            Title = alert.Title ?? alert.Message,
            Detail = alert.Detail ?? alert.Message,
            TimeText = Display(alert.CreatedAt, clock).ToString("h:mm tt", CultureInfo.InvariantCulture),
            DateTimeText = Display(alert.CreatedAt, clock).ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture),
            ValueText = WithUnit(alert.Value, alert.Unit),
            BoundText = WithUnit(alert.Threshold, alert.Unit),
            BoundLabel = alert.Severity == "critical" ? "Critical bound" : alert.Severity == "warning" ? "Warning bound" : "Bound",
            StartedText = alert.DurationSeconds is double duration
                ? $"{Display(alert.CreatedAt, clock).ToString("h:mm tt", CultureInfo.InvariantCulture)} ({Minutes(duration)} min)"
                : Display(alert.CreatedAt, clock).ToString("h:mm tt", CultureInfo.InvariantCulture),
            TargetText = StripStageSuffix(alert.TargetText, alert.Stage),
            IsCritical = alert.Severity == "critical",
            IsWarning = alert.Severity == "warning",
            IsFault = alert.Severity == "sensorFault" || alert.Category == "sensorFault",
            IsMaintenance = alert.Severity == "maintenance" || alert.Category == "maintenance",
            AckText = alert.AcknowledgedAt is null ? "No" : "Yes"
        };
    }

    private static bool IsOpen(AlertDto alert) => alert.Active && alert.AcknowledgedAt is null;

    private static int SeverityRank(AlertDto alert) => alert.Severity switch
    {
        "critical" => 4,
        "warning" => 3,
        "sensorFault" => 2,
        "maintenance" => 1,
        _ => 0
    };

    private static DateTimeOffset HistoryTime(AlertDto alert) =>
        alert.ClearedAt ?? alert.AcknowledgedAt ?? alert.CreatedAt;

    public static string StripStageSuffix(string? text, string? stage)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "—";
        var trimmed = text.Trim();
        var marker = trimmed.LastIndexOf('·');
        if (marker < 0)
            return trimmed;
        var tail = trimmed[(marker + 1)..].Trim();
        if (tail.Length == 0 || !IsStageSuffix(tail, stage))
            return trimmed;
        var kept = trimmed[..marker].Trim();
        return kept.Length == 0 ? "—" : kept;
    }

    private static bool IsStageSuffix(string tail, string? stage)
    {
        if (stage is not null && tail.Equals(stage, StringComparison.OrdinalIgnoreCase))
            return true;
        var word = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return word.ToLowerInvariant() is "vegetative" or "fruiting" or "flowering" or "flower" or "propagation" or "seedling" or "clone" or "cloning" or "harvest" or "veg";
    }

    public static void ApplyDliInventory(IReadOnlyList<MetricInventoryDto> metrics, HomeViewModel home, TrendsViewModel trends)
    {
        var dli = metrics.FirstOrDefault(metric => metric.Metric.Equals("dli", StringComparison.OrdinalIgnoreCase));
        if (dli is null || !dli.Installed)
        {
            home.Dli.IsInstalled = false;
            trends.DliText = "Not installed";
            return;
        }

        home.Dli.IsInstalled = true;
        trends.DliText = string.IsNullOrWhiteSpace(home.Dli.ValueText) ? "—" : home.Dli.ValueText;
    }

    public static void ApplyCalibrations(IReadOnlyList<CalibrationRecordDto> records, CalibrationViewModel view, IServerClock? clock = null)
    {
        var probe = view.Probes.FirstOrDefault(item => item.Glyph == "ph");
        if (probe is null)
            return;
        var latest = records
            .Where(record => record.Metric is null || record.Metric.Equals("ph", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(record => record.PerformedUtc ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        if (latest is null)
        {
            probe.Status = "Not calibrated yet";
            probe.DueText = "Not calibrated yet";
            probe.CalibratedText = "";
            probe.DueSoon = false;
            return;
        }

        probe.CalibratedText = latest.PerformedUtc is DateTimeOffset at
            ? "Calibrated " + Display(at, clock).ToString("MMM d", CultureInfo.InvariantCulture)
            : "";
        var due = latest.DueState is "due" or "dueSoon" or "overdue";
        probe.DueSoon = due;
        probe.DueText = latest.DueState switch
        {
            "overdue" => "Overdue",
            "dueSoon" or "due" => DueLabel(latest.NextDueUtc, clock),
            _ => "Up to date"
        };
        probe.Status = string.Join(" · ", new[] { probe.CalibratedText, probe.DueText }.Where(part => part.Length > 0));
    }

    private static string DueLabel(DateTimeOffset? nextDue, IServerClock? clock)
    {
        if (nextDue is not DateTimeOffset due)
            return "Due";
        var days = (int)Math.Ceiling((due - (clock?.UtcNow ?? DateTimeOffset.Now)).TotalDays);
        if (days <= 0)
            return "Due";
        return days == 1 ? "Due in 1 day" : $"Due in {days} days";
    }

    public static void ApplyWizard(CalibrationWizardDto wizard, CalibrationWizardViewModel view)
    {
        if (!string.IsNullOrWhiteSpace(wizard.Note))
            view.Note = wizard.Note;
    }

    public static void ApplySession(CalibrationSessionDto session, CalibrationWizardViewModel view)
    {
        view.SessionBound = session.Status == "inProgress";
        view.StepCount = session.StepCount == 0 ? 5 : session.StepCount;
        view.StepKind = session.StepKind ?? "";
        view.StepName = session.StepName ?? "";
        view.CanCapture = session.CanCapture;
        view.CanSkip = session.CanSkip;
        view.HighSkipped = session.HighSkipped;
        view.DosingPaused = session.DosingPaused;
        view.IsStable = session.Stability?.Stable == true;
        view.Step = session.Step == 0 ? 1 : session.Step;
        if (session.Stability is { } stability)
        {
            view.Stability = string.IsNullOrWhiteSpace(stability.Label) ? view.Stability : stability.Label;
            view.Drift = FormatDrift(stability);
            view.StabilityRule = stability.Rule ?? "";
        }
        else
        {
            view.Drift = "";
        }

        view.MidCaptured = session.Step > 2;
        view.LowCaptured = session.Step > 3;
        view.HighCaptured = session.Step > 4 && !session.HighSkipped;
    }

    public static void ApplyDosing(DosingStatusDto dosing, CalibrationWizardViewModel view)
    {
        if (dosing.CalibrationPaused)
            view.DosingPaused = true;
    }

    private static string FormatDrift(CalibrationStabilityDto stability)
    {
        if (stability.Drift is not double drift)
            return "";
        var unit = string.IsNullOrWhiteSpace(stability.DriftUnit) ? "pH" : stability.DriftUnit;
        var window = stability.WindowSeconds is int seconds ? $" over {seconds} s" : "";
        return $"Drift {drift.ToString("0.####", CultureInfo.InvariantCulture)} {unit}{window}";
    }

    private static ActuatorDto? Find(DashboardResponse dash, string kind) =>
        dash.Actuators.FirstOrDefault(item => ActuatorKinds.Matches(item.Kind, kind));

    private static MetricViewModel? Tile(HomeViewModel home, string metric) => metric switch
    {
        "temperature" => home.Temperature,
        "humidity" => home.Humidity,
        "vpd" => home.Vpd,
        "ph" => home.Ph,
        "ec" => home.Ec,
        "co2" => home.Co2,
        "solutionTemperature" => home.SolutionTemp,
        "reservoirLevel" => home.Reservoir,
        "dli" => home.Dli,
        "dissolvedOxygen" => home.Do,
        _ => null
    };

    private static int Minutes(double seconds) => Math.Max(1, (int)Math.Ceiling(seconds / 60.0));

    private static bool IsTemperatureUnit(string? unit) => unit is "C" or "degC";

    private static double? Display(double? celsiusOrNative, bool temperature) =>
        celsiusOrNative is null ? null : temperature ? TemperatureConverter.ToFahrenheit(celsiusOrNative.Value) : celsiusOrNative;

    private static string BasisFromBadge(string? badge) => badge switch
    {
        "EJ" => "engineering judgment",
        "Derived" => "derived",
        "Adapted" => "source-adapted",
        _ => "source"
    };

    private static string Summary(SetpointDto setpoint)
    {
        var temperature = IsTemperatureUnit(setpoint.Unit);
        var target = Display(setpoint.Target, temperature);
        var low = Display(setpoint.RangeLow, temperature);
        var high = Display(setpoint.RangeHigh, temperature);
        if (target is null && low is null && high is null)
            return "No range";

        if (temperature)
        {
            string Round(double? value) => value is null ? "—" : Math.Round(value.Value).ToString("0", CultureInfo.InvariantCulture);
            return $"{target?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"} °F · {Round(low)}–{Round(high)} °F";
        }

        if (setpoint.Unit is not null && setpoint.Unit.Contains('%', StringComparison.Ordinal))
            return $"{Math.Round(target ?? 0).ToString("0", CultureInfo.InvariantCulture)} % · {FormatBound(low)}–{FormatBound(high)} %";
        if (setpoint.Unit == "pH")
            return $"{target?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"} · {low?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"}–{high?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"}";
        if (setpoint.Unit == "kPa")
            return $"{target?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"} · {low?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"}–{high?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—"} kPa";

        return $"{FormatBound(target)}–{FormatBound(high)} {setpoint.Unit}".Trim();
    }

    private static string Dynamics(SetpointDto setpoint, bool temperature)
    {
        var delay = setpoint.PersistenceSeconds is null && setpoint.CriticalPersistenceSeconds is null
            ? ""
            : $"Delay {MinutesOrDash(setpoint.PersistenceSeconds)} / {MinutesOrDash(setpoint.CriticalPersistenceSeconds)} min";
        var hysteresis = setpoint.Hysteresis is null
            ? ""
            : temperature
                ? $"hyst. {(setpoint.Hysteresis.Value * 9.0 / 5.0).ToString("0.0", CultureInfo.InvariantCulture)} °F"
                : $"hyst. {FormatBound(setpoint.Hysteresis)}";
        return string.Join(" · ", new[] { delay, hysteresis }.Where(part => part.Length > 0));
    }

    private static string MinutesOrDash(int? seconds) =>
        seconds is null ? "—" : Math.Max(1, seconds.Value / 60).ToString(CultureInfo.InvariantCulture);

    private static string AlarmLine(string word, SetpointDto setpoint, bool temperature, double? low, double? high)
    {
        string Side(string op, double? raw)
        {
            var shown = Display(raw, temperature);
            if (shown is null)
                return "";
            var text = temperature
                ? shown.Value.ToString("0.0", CultureInfo.InvariantCulture)
                : FormatBound(shown);
            return $"{op} {text}";
        }

        var body = string.Join(" or ", new[] { Side("<", low), Side(">", high) }.Where(part => part.Length > 0));
        if (body.Length == 0)
            return "";
        var unit = temperature ? " °F"
            : setpoint.Unit is not null && setpoint.Unit.Contains('%', StringComparison.Ordinal) ? " %"
            : setpoint.Unit is "pH" or "kPa" or "mS/cm" or "ppm" or "mol" ? " " + setpoint.Unit
            : "";
        return $"{word} alarm if {body}{unit}";
    }

    private static string WithUnit(double? value, string? unit)
    {
        if (value is null)
            return "—";
        var text = value.Value.ToString("0.##", CultureInfo.InvariantCulture);
        var shown = DisplayUnit(unit);
        return string.IsNullOrEmpty(shown) ? text : $"{text} {shown}";
    }

    /// <summary>A humidity bound stored as <c>%</c> or <c>%RH</c> is shown as <c>%</c>.</summary>
    private static string DisplayUnit(string? unit) => unit is "%" or "%RH" ? "%" : unit ?? "";

    private static (double Step, int Decimals, string Unit) StepFor(SetpointDto setpoint, bool temperature)
    {
        if (temperature)
            return (0.1, 1, "°F");
        return setpoint.Unit switch
        {
            "kPa" => (0.1, 2, "kPa"),
            "pH" => (0.1, 2, "pH"),
            "mS/cm" => (0.1, 2, "mS/cm"),
            "ppm" => (50, 0, "ppm"),
            "mol" => (1, 1, "mol"),
            "%" => (1, 0, "%"),
            _ => (1, 1, setpoint.Unit ?? "")
        };
    }

    private static string RangeText(double? low, double? high, string metric, bool temperature)
    {
        if (low is null && high is null)
            return "";
        var unit = UnitLabel(metric, temperature);
        string Bound(double raw) => temperature
            ? Math.Round(TemperatureConverter.ToFahrenheit(raw)).ToString("0", CultureInfo.InvariantCulture)
            : metric == "ph" ? raw.ToString("0.0", CultureInfo.InvariantCulture) : FormatBound(raw);
        var left = low is null ? "" : Bound(low.Value);
        var right = high is null ? "" : Bound(high.Value);
        return $"{left}–{right} {unit}".Trim();
    }

    private static string FormatNumber(double value, string metric) => metric switch
    {
        "temperature" or "solutionTemperature" => value.ToString("0.0", CultureInfo.InvariantCulture),
        "humidity" or "reservoirLevel" or "co2" => value.ToString("0", CultureInfo.InvariantCulture),
        "ph" => value.ToString("0.0", CultureInfo.InvariantCulture),
        "vpd" or "ec" or "dissolvedOxygen" => value.ToString("0.00", CultureInfo.InvariantCulture),
        _ => value.ToString("0.0", CultureInfo.InvariantCulture)
    };

    private static string FormatBound(double? value) =>
        value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—";

    private static string UnitLabel(string metric, bool temperature) => temperature ? "°F" : metric switch
    {
        "humidity" or "reservoirLevel" => "%",
        "vpd" => "kPa",
        "ph" => "pH",
        "ec" => "mS/cm",
        "co2" => "ppm",
        "dli" => "mol",
        "dissolvedOxygen" => "mg/L",
        _ => ""
    };

    private static string Title(string metric) => metric switch
    {
        "temperature" => "Air temperature",
        "humidity" => "Humidity",
        "vpd" => "VPD",
        "ph" => "pH",
        "ec" => "EC",
        "co2" => "CO₂",
        _ => metric
    };

    private static (double Min, double Max) Axis(
        string metric,
        double[] series,
        double? low,
        double? high,
        double? nightLow,
        double? nightHigh,
        bool temperature)
    {
        var values = series.ToList();
        void Include(double? bound)
        {
            if (bound is double value)
                values.Add(temperature ? TemperatureConverter.ToFahrenheit(value) : value);
        }

        Include(low);
        Include(high);
        Include(nightLow);
        Include(nightHigh);
        if (values.Count == 0)
        {
            return metric switch
            {
                "humidity" => (10, 90),
                "temperature" or "solutionTemperature" => (50, 90),
                "ph" => (5, 7),
                "vpd" => (0, 2),
                _ => (0, 1)
            };
        }

        var min = values.Min();
        var max = values.Max();
        var pad = Math.Max(1, (max - min) * 0.15);
        return (min - pad, max + pad);
    }

    private static double GapFraction(HistoryResponse history, DateTimeOffset from, DateTimeOffset to)
    {
        var windowHours = Math.Max(1, (to - from).TotalHours);
        var stepHours = history.Bucket == "day" || history.Range == "30d" ? 24d : 1d;
        return Math.Min(1, 1.5 * stepHours / windowHours);
    }

    private static List<(double From, double To)> Spans(
        IEnumerable<(DateTimeOffset From, DateTimeOffset To)> items,
        Func<DateTimeOffset, double> fraction)
    {
        var spans = new List<(double From, double To)>();
        foreach (var (start, end) in items)
        {
            var from = fraction(start);
            var to = fraction(end);
            if (to > from)
                spans.Add((from, to));
        }

        return TrendChart.MergeSpans(spans).ToList();
    }

    private static DateTimeOffset Display(DateTimeOffset utc, IServerClock? clock) =>
        clock is null ? utc.ToLocalTime() : clock.ToDisplay(utc);
}
