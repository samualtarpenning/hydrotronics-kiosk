using System.Text.Json;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

public class AirQualityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Warming_up_has_no_value_and_is_not_carbon_dioxide()
    {
        var metric = JsonSerializer.Deserialize(
            """{"metric":"airquality","installed":true,"value":null,"unit":"counts","error":"warming up"}""",
            HydroponicsJsonContext.Default.DashboardMetricDto);
        Assert.NotNull(metric);
        Assert.Equal("warming up", metric!.Error);

        var home = new HomeViewModel();
        ScreenMapper.ApplyAirQuality(home, metric, [], Now);
        Assert.Equal("Warming up", home.Air.Caption);
        Assert.True(home.Air.ShowPlaceholder);
        Assert.False(home.Air.ShowSeries);
        Assert.False(home.Co2.IsInstalled);
    }

    [Fact]
    public void Missing_usual_level_is_learned_from_history_and_optional_fields_win()
    {
        var samples = Hourly(390, 24);
        var metric = new DashboardMetricDto
        {
            Metric = "airquality",
            Installed = true,
            Value = 402,
            Unit = "counts",
            Status = "ok"
        };
        var derived = AirQualityReading.Assess(metric, samples, Now);
        Assert.Equal(AirQualityKind.Near, derived.Kind);
        Assert.NotNull(derived.UsualCounts);
        Assert.True(derived.UsualIsAssumed);
        Assert.InRange(derived.SignedPercent!.Value, -10, 10);

        var aliased = JsonSerializer.Deserialize(
            """{"metric":"airquality","installed":true,"value":500,"unit":"counts","baseline":400,"classification":"above"}""",
            HydroponicsJsonContext.Default.DashboardMetricDto);
        var above = AirQualityReading.Assess(aliased!, [], Now);
        Assert.Equal(AirQualityKind.Above, above.Kind);
        Assert.Equal(400, above.UsualCounts);
        Assert.False(above.UsualIsAssumed);
        Assert.Equal("+25 %", AirQualityReading.FormatSigned(above.SignedPercent!.Value));

        var shortHistory = samples.Take(3).ToList();
        var learning = AirQualityReading.Assess(metric, shortHistory, Now);
        Assert.Equal(AirQualityKind.Learning, learning.Kind);
        Assert.Equal("Learning usual level", learning.Caption);
        Assert.False(learning.ShowSpark);
    }

    [Fact]
    public async Task Trends_keeps_carbon_dioxide_separate_and_plots_percent_of_usual()
    {
        var now = new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
        var dash = DesignDashboard.Home(now);
        Assert.False(dash.Metrics.Single(metric => metric.Metric == "co2").Installed);
        var air = dash.Metrics.Single(metric => metric.Metric == AirQualityReading.MetricName);
        Assert.True(air.Installed);
        Assert.Equal("counts", air.Unit);
        Assert.Equal(402, air.Value);

        var api = new MockHydroponicsApi(new ManualClock(now));
        var history = await api.GetHistoryRangeAsync("airquality", "24h", CancellationToken.None);
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyAirTrend(trends, air, history, now);
        Assert.Equal(AirQualityReading.MetricName, trends.MetricKey);
        Assert.Equal(AirQualityReading.MetricName, history.Metric);
        Assert.Contains("vs usual", trends.Title, StringComparison.Ordinal);
        Assert.True(trends.AirHasUsual);
        Assert.Equal("Near usual", trends.AirNowText);
        Assert.EndsWith("counts", trends.AirRawText, StringComparison.Ordinal);
        Assert.True(trends.Plot.IsRelative);
        Assert.True(trends.Plot.HasUsual);
        Assert.False(trends.Plot.HasWarning);
        Assert.False(trends.Plot.HasDayBand);
        Assert.Equal("#A3D977", trends.Plot.SeriesColor);
        Assert.DoesNotContain("ppm", trends.AirRawText, StringComparison.OrdinalIgnoreCase);

        var co2 = await api.GetHistoryRangeAsync("co2", "24h", CancellationToken.None);
        ScreenMapper.ApplyHistory(co2, trends);
        Assert.Equal("co2", trends.MetricKey);
        Assert.False(trends.ChartInstalled);
        Assert.False(trends.IsAirQuality);
        Assert.Equal("Not installed", trends.EmptyText);
    }

    [Fact]
    public void Dashboard_readings_use_camel_case_air_quality_and_reject_faults()
    {
        var dash = new DashboardResponse
        {
            Readings =
            [
                new ReadingDto
                {
                    DeviceId = Guid.Parse("11111111-1111-4111-8111-111111111111"),
                    Metric = "airQuality",
                    Value = 312,
                    Unit = "counts",
                    RecordedAt = Now,
                    Quality = "valid",
                    Derived = false
                }
            ]
        };
        var combined = ScreenMapper.CombineAir(null, ReadingPayload.FromReadings(dash.Readings));
        var assessed = AirQualityReading.Assess(combined, [], Now);
        Assert.Equal(AirQualityKind.Learning, assessed.Kind);
        Assert.Equal(312, assessed.CurrentCounts);
        Assert.Equal("312 counts", AirQualityReading.FormatCounts(assessed.CurrentCounts));

        var fault = ReadingPayload.Parse(
            """[{"deviceId":"11111111-1111-4111-8111-111111111111","metric":"airQuality","value":1400,"unit":"counts","recordedAt":"2026-12-18T01:00:00+00:00","quality":"sensorFault","derived":false}]""");
        var hidden = ScreenMapper.CombineAir(combined, fault);
        Assert.Equal(AirQualityKind.NoSignal, AirQualityReading.Assess(hidden, [], Now).Kind);

        var outside = new DashboardMetricDto { Metric = "airQuality", Value = 1024, Unit = "counts", Quality = "valid" };
        Assert.Equal(AirQualityKind.NoSignal, AirQualityReading.Assess(outside, [], Now).Kind);
    }

    [Fact]
    public void Reading_shape_shows_raw_counts_without_usual_or_warm_up_fields()
    {
        var metric = JsonSerializer.Deserialize(
            """{"deviceId":"11111111-1111-1111-1111-111111111111","metric":"airquality","value":402,"unit":"counts","recordedAt":"2026-12-18T18:00:00Z","quality":"valid","derived":false}""",
            HydroponicsJsonContext.Default.DashboardMetricDto);
        Assert.NotNull(metric);
        Assert.False(metric!.Installed);
        Assert.Equal("valid", metric.Quality);
        Assert.Null(metric.Usual);
        Assert.Null(metric.WarmingUp);

        var assessed = AirQualityReading.Assess(metric, [], Now);
        Assert.Equal(AirQualityKind.Learning, assessed.Kind);
        Assert.Equal(402, assessed.CurrentCounts);
        Assert.False(assessed.UsualIsAssumed);

        var home = new HomeViewModel();
        ScreenMapper.ApplyAirQuality(home, metric, [], Now);
        Assert.Equal("Learning usual level", home.Air.Caption);
        Assert.NotEqual("Warming up", home.Air.Caption);

        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyAirTrend(trends, metric, new HistoryResponse
        {
            Metric = "airquality",
            SensorInstalled = true,
            Points = [new HistoryPointDto { Time = Now, Value = 402 }]
        }, Now);
        Assert.Equal("402 counts", trends.AirRawText);
        Assert.Equal("Learning usual level", trends.AirNowText);
        Assert.DoesNotContain("ppm", trends.AirRawText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sensor_fault_and_a_missing_value_are_no_signal_not_warm_up()
    {
        var fault = new DashboardMetricDto
        {
            Metric = "airquality",
            Value = 800,
            Unit = "counts",
            Quality = "sensorFault"
        };
        var faulted = AirQualityReading.Assess(fault, [], Now);
        Assert.Equal(AirQualityKind.NoSignal, faulted.Kind);
        Assert.Null(faulted.CurrentCounts);

        var missing = new DashboardMetricDto
        {
            Metric = "airquality",
            Value = null,
            Unit = "counts",
            Quality = "valid"
        };
        var absent = AirQualityReading.Assess(missing, [], Now);
        Assert.Equal(AirQualityKind.NoSignal, absent.Kind);
        Assert.NotEqual(AirQualityKind.Warming, absent.Kind);

        var home = new HomeViewModel();
        ScreenMapper.ApplyAirQuality(home, missing, [], Now);
        Assert.Equal("No signal", home.Air.Caption);

        var stale = new DashboardMetricDto
        {
            Metric = "airquality",
            Value = 402,
            Unit = "counts",
            Quality = "stale"
        };
        var staleAssessment = AirQualityReading.Assess(stale, Hourly(390, 24), Now);
        Assert.Equal(AirQualityKind.NoSignal, staleAssessment.Kind);
        Assert.Null(staleAssessment.CurrentCounts);
    }

    [Fact]
    public void Warm_up_is_shown_only_when_the_payload_says_so()
    {
        var indicated = JsonSerializer.Deserialize(
            """{"metric":"airquality","value":null,"unit":"counts","quality":"warmingUp"}""",
            HydroponicsJsonContext.Default.DashboardMetricDto);
        Assert.Equal(AirQualityKind.Warming, AirQualityReading.Assess(indicated, [], Now).Kind);

        var flagged = JsonSerializer.Deserialize(
            """{"metric":"airquality","value":null,"unit":"counts","airQualityWarmup":true}""",
            HydroponicsJsonContext.Default.DashboardMetricDto);
        Assert.Equal(AirQualityKind.Warming, AirQualityReading.Assess(flagged, [], Now).Kind);

        var readings = ReadingPayload.Parse(
            """[{"metric":"airquality","value":null,"unit":"counts","quality":"valid","airQualityWarmup":true}]""");
        var live = ScreenMapper.CombineAir(null, readings);
        Assert.Equal(AirQualityKind.Warming, AirQualityReading.Assess(live, [], Now).Kind);
    }

    [Fact]
    public void Normal_band_is_wide_enough_to_ignore_small_backend_flip_flops()
    {
        var metric = new DashboardMetricDto
        {
            Metric = "airquality",
            Installed = true,
            Value = 410,
            Unit = "counts",
            Status = "ok",
            Usual = 400,
            UsualLow = 90,
            UsualHigh = 110,
            Comparison = "above"
        };

        var assessed = AirQualityReading.Assess(metric, [], Now);

        Assert.Equal(AirQualityKind.Near, assessed.Kind);
        Assert.Equal("Near usual", assessed.Caption);
        Assert.Equal(80, assessed.BandLowPercent);
        Assert.Equal(120, assessed.BandHighPercent);
    }

    [Fact]
    public void Usual_level_threshold_and_learning_period_are_configurable()
    {
        var previous = AirQualityReading.Rules;
        try
        {
            AirQualityReading.UseRules(new AirQualityRules
            {
                NearFraction = 0.02,
                MinimumBaselinePoints = 3,
                MinimumBaselineMinutes = 0
            });

            var samples = new List<AirSample>
            {
                new(Now.AddMinutes(-2), 390),
                new(Now.AddMinutes(-1), 390),
                new(Now, 390)
            };
            var metric = new DashboardMetricDto { Metric = "airquality", Value = 402, Unit = "counts", Quality = "valid" };
            var assessed = AirQualityReading.Assess(metric, samples, Now);
            Assert.Equal(AirQualityKind.Above, assessed.Kind);
            Assert.True(assessed.UsualIsAssumed);
            Assert.Equal(98, assessed.BandLowPercent);
            Assert.Equal(102, assessed.BandHighPercent);
        }
        finally
        {
            AirQualityReading.UseRules(previous);
        }
    }

    [Fact]
    public void Hourly_history_keeps_average_when_value_is_missing()
    {
        var history = new HistoryResponse
        {
            Metric = "airQuality",
            Points =
            [
                new HistoryPointDto { Time = Now.AddHours(-2), Value = null, Average = 388 },
                new HistoryPointDto { Time = Now.AddHours(-1), Value = null, Average = 401 },
                new HistoryPointDto { Time = Now, Value = 410, Average = 999 }
            ]
        };

        var samples = AirQualityReading.Samples(history);
        Assert.Equal(3, samples.Count);
        Assert.Equal(388, samples[0].Counts);
        Assert.Equal(401, samples[1].Counts);
        Assert.Equal(410, samples[2].Counts);
    }

    [Fact]
    public void Smoothed_backend_fields_drive_status_and_percent_when_present()
    {
        var metric = new DashboardMetricDto
        {
            Metric = "airQuality",
            Installed = true,
            Value = 500,
            SmoothedValue = 420,
            Baseline24h = 400,
            PercentOfBaseline = 105,
            AdvisoryState = "Normal",
            Unit = "counts",
            Status = "ok"
        };
        var assessment = AirQualityReading.Assess(metric, [], Now);
        Assert.Equal(AirQualityKind.Near, assessment.Kind);
        Assert.Equal("Near usual", assessment.Caption);
        Assert.Equal(420, assessment.CurrentCounts);
        Assert.Equal(400, assessment.UsualCounts);
        Assert.Equal("+5 %", AirQualityReading.FormatSigned(assessment.SignedPercent!.Value));

        metric.AdvisoryState = "Elevated";
        metric.PercentOfBaseline = 118;
        var elevated = AirQualityReading.Assess(metric, [], Now);
        Assert.Equal(AirQualityKind.Above, elevated.Kind);
        Assert.Equal("Above usual", elevated.Caption);
        Assert.Equal("+18 %", AirQualityReading.FormatSigned(elevated.SignedPercent!.Value));

        metric.AdvisoryState = "Calibrating";
        var calibrating = AirQualityReading.Assess(metric, [], Now);
        Assert.Equal(AirQualityKind.Learning, calibrating.Kind);
        Assert.Equal("Calibrating", calibrating.Caption);

        metric.AdvisoryState = null;
        metric.SmoothedValue = null;
        metric.Baseline24h = null;
        metric.PercentOfBaseline = null;
        metric.Value = 402;
        var fallback = AirQualityReading.Assess(metric, Hourly(390, 24), Now);
        Assert.Equal(AirQualityKind.Near, fallback.Kind);
        Assert.True(fallback.UsualIsAssumed);
    }

    [Fact]
    public async Task History_accepts_the_aqi_metric_alias()
    {
        Assert.True(AirQualityReading.IsName("aqi"));
        Assert.True(AirQualityReading.IsName("air_quality"));
        var api = new MockHydroponicsApi(new ManualClock(Now));
        var history = await api.GetHistoryRangeAsync("aqi", "24h", CancellationToken.None);
        Assert.Equal(AirQualityReading.MetricName, history.Metric);
        Assert.NotEmpty(history.Points);
        Assert.All(history.Points, point => Assert.NotNull(point.Value));
    }

    [Fact]
    public void Current_readings_accept_the_backend_reading_list()
    {
        var readings = ReadingPayload.Parse(
            """
            [
              {"deviceId":"11111111-1111-1111-1111-111111111111","metric":"airquality","value":402,"unit":"counts","recordedAt":"2026-12-18T18:00:00Z","quality":"valid","derived":false},
              {"deviceId":"11111111-1111-1111-1111-111111111111","metric":"aqi","value":410,"unit":"counts","recordedAt":"2026-12-18T18:00:05Z","quality":"sensorFault","derived":false}
            ]
            """);
        var air = Assert.Single(readings.Metrics, item => item.Metric == MetricId.AirQuality && item.Value == 402);
        Assert.Equal(ReadingQuality.Ok, air.Quality);
        Assert.Equal("counts", air.Unit);
        Assert.Equal(ReadingQuality.Fault, readings.Metrics.Single(item => item.Value == 410).Quality);

        var wrapped = ReadingPayload.Parse(
            """{"timestamp":"2026-12-18T18:00:00Z","metrics":[{"metric":"air_quality","value":402,"unit":"counts","quality":"valid","recordedAt":"2026-12-18T18:00:00Z"}]}""");
        Assert.Equal(402, wrapped.Metrics.Single().Value);
        Assert.Equal(MetricId.AirQuality, wrapped.Metrics.Single().Metric);

        var dashboard = new DashboardMetricDto { Metric = "airquality", Installed = true, Value = 390, Unit = "counts", Status = "ok" };
        var placeholder = new CurrentReadings
        {
            Metrics = [new MetricReading { Metric = MetricId.AirQuality, Value = null, Quality = ReadingQuality.NotInstalled, Installed = false }]
        };
        Assert.Equal(390, ScreenMapper.CombineAir(dashboard, placeholder)!.Value);

        var live = ScreenMapper.CombineAir(null, readings);
        Assert.Equal(402, live!.Value);
        Assert.Equal("valid", live.Quality);
    }

    [Fact]
    public async Task Profile_and_calibration_do_not_treat_air_quality_as_carbon_dioxide()
    {
        var api = new MockHydroponicsApi();
        var profile = await api.GetProfileAsync(CancellationToken.None);
        var editor = new ProfileEditorViewModel();
        ScreenMapper.ApplyProfile(profile, editor, AirQualityReading.MetricName);
        var air = Assert.Single(editor.Parameters, item => item.Key == AirQualityReading.MetricName);
        Assert.Equal("Air quality", air.Name);
        Assert.Equal("Compared with usual level · no targets", air.Summary);
        Assert.False(air.HasTargets);
        Assert.False(editor.SelectedHasTargets);
        Assert.Equal("CO₂", Assert.Single(editor.Parameters, item => item.Key == "co2_ppm").Name);
        Assert.False(editor.Parameters.Single(item => item.Key == "co2_ppm").IsInstalled);

        var calibration = new CalibrationViewModel(new TopBarViewModel());
        var sensor = Assert.Single(calibration.Probes, probe => probe.Glyph == "air");
        Assert.False(sensor.CanCalibrate);
        Assert.True(sensor.ShowsLearnedStatus);
        Assert.Contains("usual level", sensor.LearnedText, StringComparison.Ordinal);
        Assert.True(calibration.Probes.Single(probe => probe.Glyph == "ph").CanCalibrate);
        Assert.False(calibration.Probes.Single(probe => probe.Glyph == "co2").Installed);
    }

    private static List<AirSample> Hourly(double center, int hours)
    {
        var start = Now.AddHours(-(hours - 1));
        return Enumerable.Range(0, hours)
            .Select(index => new AirSample(start.AddHours(index), center + 4 * Math.Sin(index / 3.0)))
            .ToList();
    }
}
