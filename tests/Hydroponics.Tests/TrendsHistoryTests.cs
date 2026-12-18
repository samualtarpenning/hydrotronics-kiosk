using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
        Assert.Equal(30, trends.Plot.AxisMin);
        Assert.Equal(100, trends.Plot.AxisMax);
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
            AxisMin = 30,
            AxisMax = 100,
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
}
