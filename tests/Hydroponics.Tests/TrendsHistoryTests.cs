using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hydroponics.ApiClient.Http;
using Hydroponics.App.Controls;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Units;

namespace Hydroponics.Tests;

public class TrendsHistoryTests
{
    private static readonly DateTimeOffset WindowFrom = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowTo = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Hourly_points_use_average_when_value_is_null()
    {
        var json = """
            {
              "metric": "temperature",
              "bucket": "hour",
              "sensorInstalled": true,
              "range": "24h",
              "from": "2026-12-17T10:00:00Z",
              "to": "2026-12-18T10:00:00Z",
              "points": [
                { "time": "2026-12-17T16:00:00Z", "value": null, "average": 20, "sampleCount": null },
                { "time": "2026-12-17T17:00:00Z", "value": null, "average": 21, "sampleCount": 4 }
              ],
              "bands": [
                { "fromUtc": "2026-12-17T22:00:00Z", "toUtc": "2026-12-18T06:00:00Z", "phase": "night", "rangeLow": 16, "rangeHigh": 20 },
                { "fromUtc": "2026-12-18T06:00:00Z", "toUtc": "2026-12-18T10:00:00Z", "phase": "day", "rangeLow": 20, "rangeHigh": 24, "warnHigh": 26 }
              ]
            }
            """;
        var history = JsonSerializer.Deserialize(json, HydroponicsJsonContext.Default.HistoryResponse)!;
        Assert.Null(history.Points[0].SampleCount);
        Assert.Equal(4, history.Points[1].SampleCount);

        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(history, trends);

        Assert.Equal(2, trends.Plot.Values.Length);
        Assert.Equal(TemperatureConverter.ToFahrenheit(20), trends.Plot.Values[0], 3);
        Assert.Equal(TemperatureConverter.ToFahrenheit(21), trends.Plot.Values[1], 3);
        Assert.True(trends.Plot.HasDayBand);
        Assert.True(trends.Plot.HasNightBand);

        history.Metric = "humidity";
        history.Points[0].Average = 62;
        history.Points[1].Average = 64;
        ScreenMapper.ApplyHistory(history, trends);
        Assert.Equal([62, 64], trends.Plot.Values);
        Assert.Equal(10, trends.Plot.AxisMin);
        Assert.Equal(90, trends.Plot.AxisMax);
        Assert.False(trends.Plot.HasWarning);
    }

    [Fact]
    public void Air_quality_samples_use_average_and_keep_the_count_range()
    {
        var history = new HistoryResponse
        {
            Metric = "airQuality",
            Points =
            [
                new HistoryPointDto { Time = WindowFrom.AddHours(6), Value = null, Average = 400, SampleCount = null },
                new HistoryPointDto { Time = WindowFrom.AddHours(7), Value = null, Average = 1024, SampleCount = 2 },
                new HistoryPointDto { Time = WindowFrom.AddHours(8), Value = 410, Average = 999, SampleCount = 2 }
            ]
        };

        var samples = AirQualityReading.Samples(history);
        Assert.Equal(2, samples.Count);
        Assert.Equal(400, samples[0].Counts);
        Assert.Equal(410, samples[1].Counts);

        history.From = WindowFrom;
        history.To = WindowTo;
        history.Range = "24h";
        history.Bucket = "hour";
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(history, trends);
        Assert.Equal(2, trends.Plot.Values.Length);
        Assert.Equal(400, trends.Plot.Values[0]);
        Assert.Equal(6.0 / 24.0, trends.Plot.Fractions[0], 5);
        Assert.Equal(8.0 / 24.0, trends.Plot.Fractions[1], 5);
    }

    [Fact]
    public void Partial_24h_history_keeps_timestamps_and_midnight_target_bands()
    {
        var points = new List<HistoryPointDto>();
        for (var hour = 0; hour < 18; hour++)
        {
            points.Add(new HistoryPointDto
            {
                Time = WindowFrom.AddHours(6 + hour),
                Value = null,
                Average = 20 + hour * 0.1,
                SampleCount = 3
            });
        }

        var history = new HistoryResponse
        {
            Metric = "temperature",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo,
            Points = points,
            Bands =
            [
                new HistoryBand
                {
                    FromUtc = new DateTimeOffset(2026, 12, 17, 22, 0, 0, TimeSpan.Zero),
                    ToUtc = new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.Zero),
                    Phase = "night",
                    RangeLow = 16,
                    RangeHigh = 20
                },
                new HistoryBand
                {
                    FromUtc = new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.Zero),
                    ToUtc = WindowTo,
                    Phase = "day",
                    RangeLow = 20,
                    RangeHigh = 24,
                    WarnHigh = 26
                }
            ]
        };

        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(history, trends);

        Assert.Equal(18, trends.Plot.Values.Length);
        Assert.Equal(18, trends.Plot.Fractions.Length);
        Assert.All(trends.Plot.Fractions, fraction => Assert.InRange(fraction, 0, 1));
        Assert.Equal(6.0 / 24.0, trends.Plot.Fractions[0], 5);
        Assert.Equal(23.0 / 24.0, trends.Plot.Fractions[^1], 5);
        Assert.True(trends.Plot.Fractions[0] > 0.2);
        Assert.True(trends.Plot.Fractions[^1] < 0.99);
        Assert.Contains(trends.Plot.Fractions, fraction => Math.Abs(fraction - 14.0 / 24.0) < 0.001);

        Assert.True(trends.Plot.HasDayBand);
        Assert.True(trends.Plot.HasNightBand);
        Assert.Equal(TemperatureConverter.ToFahrenheit(20), trends.Plot.DayLow, 3);
        Assert.Equal(TemperatureConverter.ToFahrenheit(24), trends.Plot.DayHigh, 3);
        Assert.Equal(TemperatureConverter.ToFahrenheit(16), trends.Plot.NightLow, 3);
        Assert.Equal(TemperatureConverter.ToFahrenheit(20), trends.Plot.NightHigh, 3);
        var night = Assert.Single(trends.Plot.Nights);
        Assert.Equal(12.0 / 24.0, night.From, 5);
        Assert.Equal(20.0 / 24.0, night.To, 5);
        Assert.True(trends.Plot.AxisMax > trends.Plot.AxisMin);
        Assert.True(trends.Plot.AxisMin < trends.Plot.NightLow);
        Assert.True(trends.Plot.AxisMax > trends.Plot.DayHigh);
    }

    [Fact]
    public void Empty_and_single_point_histories_keep_target_bands_and_axis()
    {
        var bands = new List<HistoryBand>
        {
            new()
            {
                FromUtc = WindowFrom,
                ToUtc = WindowFrom.AddHours(8),
                Phase = "night",
                RangeLow = 16,
                RangeHigh = 20
            },
            new()
            {
                FromUtc = WindowFrom.AddHours(8),
                ToUtc = WindowTo,
                Phase = "day",
                RangeLow = 20,
                RangeHigh = 24,
                WarnHigh = 26
            }
        };

        var empty = new HistoryResponse
        {
            Metric = "temperature",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo,
            Bands = bands
        };
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(empty, trends);
        Assert.Empty(trends.Plot.Values);
        Assert.Equal("Not enough history yet", trends.EmptyText);
        Assert.True(trends.ShowHistoryMessage);
        Assert.True(trends.Plot.HasDayBand);
        Assert.True(trends.Plot.HasNightBand);
        Assert.Single(trends.Plot.Nights);
        Assert.True(trends.Plot.AxisMax > trends.Plot.AxisMin);
        Assert.InRange(trends.Plot.DayLow, trends.Plot.AxisMin, trends.Plot.AxisMax);
        Assert.InRange(trends.Plot.DayHigh, trends.Plot.AxisMin, trends.Plot.AxisMax);

        empty.Points =
        [
            new HistoryPointDto
            {
                Time = WindowFrom.AddHours(15),
                Value = null,
                Average = 21.5,
                SampleCount = null
            }
        ];
        ScreenMapper.ApplyHistory(empty, trends);
        Assert.Single(trends.Plot.Values);
        Assert.Single(trends.Plot.Fractions);
        Assert.Equal(15.0 / 24.0, trends.Plot.Fractions[0], 5);
        Assert.Equal(TemperatureConverter.ToFahrenheit(21.5), trends.Plot.Values[0], 3);
        Assert.True(trends.Plot.HasDayBand);
        Assert.True(trends.Plot.HasNightBand);
        Assert.True(trends.Plot.AxisMax > trends.Plot.AxisMin);
    }

    [AvaloniaFact]
    public void Chart_renders_target_bands_with_zero_or_one_point()
    {
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(new HistoryResponse
        {
            Metric = "humidity",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo,
            Bands =
            [
                new HistoryBand { FromUtc = WindowFrom, ToUtc = WindowFrom.AddHours(8), Phase = "night", RangeLow = 70, RangeHigh = 88 },
                new HistoryBand { FromUtc = WindowFrom.AddHours(8), ToUtc = WindowTo, Phase = "day", RangeLow = 50, RangeHigh = 70, WarnHigh = 80 }
            ]
        }, trends);

        var chart = new TrendChart
        {
            Width = 640,
            Height = 280,
            Plot = trends.Plot
        };
        var window = new Window
        {
            Width = 640,
            Height = 280,
            Content = chart
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(window.CaptureRenderedFrame());

        chart.Plot = new TrendPlot
        {
            Values = [62],
            Fractions = [15.0 / 24.0],
            AxisMin = 10,
            AxisMax = 90,
            HasDayBand = true,
            DayLow = 50,
            DayHigh = 70,
            HasNightBand = true,
            NightLow = 70,
            NightHigh = 88,
            Nights = [(0, 8.0 / 24.0)]
        };
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(window.CaptureRenderedFrame());
        window.Close();
    }

    [Fact]
    public void Humidity_axis_is_10_to_90_and_trends_has_no_day_warning()
    {
        var history = new HistoryResponse
        {
            Metric = "humidity",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo,
            Points =
            [
                new HistoryPointDto { Time = WindowFrom.AddHours(20), Value = 70, Average = 70, SampleCount = 1 },
                new HistoryPointDto { Time = WindowFrom.AddHours(21), Value = 75, Average = 75, SampleCount = 1 },
                new HistoryPointDto { Time = WindowFrom.AddHours(22), Value = 82, Average = 82, SampleCount = 1 }
            ],
            Bands =
            [
                new HistoryBand
                {
                    FromUtc = WindowFrom,
                    ToUtc = WindowFrom.AddHours(6),
                    Phase = "night",
                    RangeLow = 70,
                    RangeHigh = 88
                },
                new HistoryBand
                {
                    FromUtc = WindowFrom.AddHours(4),
                    ToUtc = WindowFrom.AddHours(6),
                    Phase = "night",
                    RangeLow = 70,
                    RangeHigh = 88
                },
                new HistoryBand
                {
                    FromUtc = WindowFrom.AddHours(6),
                    ToUtc = WindowFrom.AddHours(22),
                    Phase = "day",
                    RangeLow = 50,
                    RangeHigh = 70,
                    WarnHigh = 80
                },
                new HistoryBand
                {
                    FromUtc = WindowFrom.AddHours(22),
                    ToUtc = WindowTo,
                    Phase = "night",
                    RangeLow = 70,
                    RangeHigh = 88
                }
            ]
        };

        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(history, trends);

        Assert.Equal(10, trends.Plot.AxisMin);
        Assert.Equal(90, trends.Plot.AxisMax);
        Assert.Equal(10, trends.AxisMin);
        Assert.Equal(90, trends.AxisMax);
        Assert.False(trends.Plot.HasWarning);
        Assert.Equal(2, trends.Plot.Marker);
        Assert.Equal(2, trends.Plot.Nights.Count);
        Assert.Equal(0, trends.Plot.Nights[0].From, 5);
        Assert.Equal(6.0 / 24.0, trends.Plot.Nights[0].To, 5);
        Assert.Equal(22.0 / 24.0, trends.Plot.Nights[1].From, 5);
        Assert.Equal(1, trends.Plot.Nights[1].To, 5);

        var days = TrendChart.DaySpans(trends.Plot.Nights);
        var day = Assert.Single(days);
        Assert.Equal(trends.Plot.Nights[0].To, day.From, 5);
        Assert.Equal(trends.Plot.Nights[1].From, day.To, 5);
        Assert.Empty(TrendChart.DaySpans([(0, 1)]));
    }

    [Fact]
    public void Empty_humidity_history_keeps_the_10_to_90_axis()
    {
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(new HistoryResponse
        {
            Metric = "humidity",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo
        }, trends);

        Assert.Equal(10, trends.Plot.AxisMin);
        Assert.Equal(90, trends.Plot.AxisMax);
        Assert.False(trends.Plot.HasWarning);
        Assert.Equal(-1, trends.Plot.Marker);
    }

    [Fact]
    public void Axis_ticks_are_clean_for_each_trends_metric()
    {
        AssertTicks(10, 90, 90, 80, 70, 60, 50, 40, 30, 20, 10);
        AssertTicks(50, 90, 90, 85, 80, 75, 70, 65, 60, 55, 50);
        AssertTicks(0, 2, 2, 1.5, 1, 0.5, 0);
        AssertTicks(5, 7, 7, 6.5, 6, 5.5, 5);
        AssertTicks(70, 140, 140, 130, 120, 110, 100, 90, 80, 70);
        AssertTicks(400, 1200, 1200, 1100, 1000, 900, 800, 700, 600, 500, 400);
        AssertTicks(0, 1023, 1000, 800, 600, 400, 200, 0);
    }

    [AvaloniaFact]
    public void Humidity_chart_renders_without_a_day_warning_pill()
    {
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyHistory(new HistoryResponse
        {
            Metric = "humidity",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = WindowFrom,
            To = WindowTo,
            Points = Enumerable.Range(0, 24).Select(hour =>
            {
                var value = hour < 18 ? 62d : 70 + (hour - 18) * 4d;
                return new HistoryPointDto
                {
                    Time = WindowFrom.AddHours(hour),
                    Value = value,
                    Average = value,
                    SampleCount = 1
                };
            }).ToList(),
            Bands =
            [
                new HistoryBand { FromUtc = WindowFrom, ToUtc = WindowFrom.AddHours(6), Phase = "night", RangeLow = 70, RangeHigh = 88 },
                new HistoryBand { FromUtc = WindowFrom.AddHours(6), ToUtc = WindowFrom.AddHours(22), Phase = "day", RangeLow = 50, RangeHigh = 70, WarnHigh = 80 },
                new HistoryBand { FromUtc = WindowFrom.AddHours(22), ToUtc = WindowTo, Phase = "night", RangeLow = 70, RangeHigh = 88 }
            ]
        }, trends);

        var view = new global::Hydroponics.App.Views.TrendsView
        {
            DataContext = trends,
            Width = 640,
            Height = 360
        };
        var window = new Window
        {
            Width = 640,
            Height = 360,
            Content = view
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        var labels = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
        Assert.Contains("Target", labels);
        Assert.Contains("Night", labels);
        Assert.DoesNotContain(labels, text => text?.Contains("Warning", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(labels, text => text?.Contains("Day warning", StringComparison.OrdinalIgnoreCase) == true);
        Assert.False(trends.Plot.HasWarning);
        Assert.Equal(10, trends.Plot.AxisMin);
        Assert.Equal(90, trends.Plot.AxisMax);
        Assert.True(trends.Plot.Marker >= 0);
        window.Close();
    }

    private static void AssertTicks(double min, double max, params double[] expected)
    {
        var ticks = TrendChart.AxisTicks(min, max);
        Assert.Equal(expected.Length, ticks.Count);
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], ticks[i], 5);
        Assert.All(ticks, tick => Assert.InRange(tick, min - 1e-6, max + 1e-6));
    }
}
