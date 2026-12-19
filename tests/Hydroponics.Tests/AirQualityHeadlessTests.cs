using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hydroponics.App;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;
using Microsoft.Extensions.DependencyInjection;

namespace Hydroponics.Tests;

public class AirQualityHeadlessTests
{
    [AvaloniaFact]
    public async Task Home_and_trends_air_quality_states_render_at_800x480()
    {
        var services = AppHost.Instance!.Services;
        var shell = services.GetRequiredService<ShellViewModel>();
        var session = services.GetRequiredService<ScreenSession>();
        var navigation = services.GetRequiredService<INavigationService>();
        var home = services.GetRequiredService<HomeViewModel>();
        navigation.Navigate(NavigationKeys.Home);
        await session.UseScenarioAsync("home");
        Dispatcher.UIThread.RunJobs();

        var window = new MainWindow(shell)
        {
            SystemDecorations = SystemDecorations.None,
            WindowState = WindowState.Normal,
            Width = 800,
            Height = 480
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Save(window, "home-800x480.png");
        Assert.Equal("Near usual", home.Air.Caption);

        // A live refresh would replace these designed states with the dashboard reading.
        await services.GetRequiredService<ILiveConnection>().StopAsync(CancellationToken.None);

        Show(window, home, new DashboardMetricDto { Metric = "airquality", Installed = true, Value = null, Unit = "counts", Error = "warming up" }, [], "Warming up");
        Save(window, "home-air-warming-800x480.png");

        var learning = new DashboardMetricDto { Metric = "airquality", Installed = true, Value = 418, Unit = "counts", Status = "ok" };
        Show(window, home, learning, [new AirSample(DateTimeOffset.Now.AddMinutes(-2), 410), new AirSample(DateTimeOffset.Now.AddMinutes(-1), 418)], "Learning usual level");
        Save(window, "home-air-learning-800x480.png");
        AssertCaptionFits(window, "Learning usual level");

        var above = new DashboardMetricDto { Metric = "airquality", Installed = true, Value = 486, Unit = "counts", Status = "ok", Usual = 392, Comparison = "above" };
        Show(window, home, above, Wave(392, 24, lift: 90), "Above usual");
        Save(window, "home-air-above-800x480.png");

        var below = new DashboardMetricDto { Metric = "airquality", Installed = true, Value = 300, Unit = "counts", Status = "ok", Usual = 400, Comparison = "below" };
        Show(window, home, below, Wave(400, 24, lift: -100), "Below usual");
        Save(window, "home-air-below-800x480.png");

        Show(window, home, new DashboardMetricDto { Metric = "airquality", Installed = true, Value = null, Unit = "counts", Status = "offline" }, [], "No signal");
        Save(window, "home-air-offline-800x480.png");

        navigation.Navigate(NavigationKeys.Trends, AirQualityReading.MetricName);
        await session.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        Save(window, "trends-airquality-near-800x480.png");

        var trends = services.GetRequiredService<TrendsViewModel>();
        var rising = History(Wave(392, 24, lift: 94), 486);
        ScreenMapper.ApplyAirTrend(trends, above, rising, DateTimeOffset.Now);
        Dispatcher.UIThread.RunJobs();
        Save(window, "trends-airquality-above-800x480.png");
        Assert.Equal("Above usual", trends.AirNowText);
        Assert.False(trends.Plot.HasWarning);

        var learningHistory = History(Wave(418, 8, lift: 0).Take(4).ToList(), 418);
        ScreenMapper.ApplyAirTrend(trends, learning, learningHistory, DateTimeOffset.Now);
        Dispatcher.UIThread.RunJobs();
        Save(window, "trends-airquality-learning-800x480.png");
        Assert.Equal("Learning usual level", trends.AirNowText);
        Assert.False(trends.Plot.IsRelative);
        Assert.Contains("counts", trends.AirRawText, StringComparison.Ordinal);

        navigation.Navigate(NavigationKeys.Trends, "co2");
        await session.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        Save(window, "trends-co2-800x480.png");
        Assert.False(trends.ChartInstalled);
        Assert.Equal("co2", trends.MetricKey);

        navigation.Navigate(NavigationKeys.Home);
        await session.LoadAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Show(MainWindow window, HomeViewModel home, DashboardMetricDto metric, IReadOnlyList<AirSample> samples, string caption)
    {
        ScreenMapper.ApplyAirQuality(home, metric, samples, DateTimeOffset.Now);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(caption, home.Air.Caption);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == caption);
    }

    private static List<AirSample> Wave(double center, int count, double lift)
    {
        var start = DateTimeOffset.Now.AddHours(-(count - 1));
        return Enumerable.Range(0, count).Select(index =>
        {
            var rise = index > count - 6 ? lift * (index - (count - 6)) / 5.0 : 0;
            return new AirSample(start.AddHours(index), center + 6 * Math.Sin(index / 2.2) + rise);
        }).ToList();
    }

    private static HistoryResponse History(IReadOnlyList<AirSample> samples, double now)
    {
        var from = samples.Count == 0 ? DateTimeOffset.Now.AddHours(-1) : samples[0].Time;
        var to = samples.Count == 0 ? DateTimeOffset.Now : samples[^1].Time;
        return new HistoryResponse
        {
            Metric = "airquality",
            Bucket = "hour",
            SensorInstalled = true,
            Range = "24h",
            From = from,
            To = to,
            Summary = new HistorySummary { Now = now, TodayMin = samples.Count == 0 ? null : samples.Min(sample => sample.Counts), TodayMax = samples.Count == 0 ? null : samples.Max(sample => sample.Counts) },
            Points = samples.Select(sample => new HistoryPointDto { Time = sample.Time, Value = sample.Counts, SampleCount = 1 }).ToList(),
            Bands = [new HistoryBand { FromUtc = from, ToUtc = from.AddHours(6), Phase = "night" }]
        };
    }

    private static void AssertCaptionFits(MainWindow window, string caption)
    {
        var text = window.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text == caption);
        var tile = window.GetVisualDescendants().OfType<Button>().First(button => button.Name == null && button.Classes.Contains("deviceChip") && button.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == "Air quality"));
        var textEnd = text.TranslatePoint(new Point(text.Bounds.Width, text.Bounds.Height), window);
        var tileOrigin = tile.TranslatePoint(new Point(0, 0), window);
        var tileEnd = tile.TranslatePoint(new Point(tile.Bounds.Width, tile.Bounds.Height), window);
        Assert.NotNull(textEnd);
        Assert.NotNull(tileOrigin);
        Assert.NotNull(tileEnd);
        Assert.True(textEnd!.Value.X <= tileEnd!.Value.X + 1, $"Caption ends at {textEnd.Value.X}, tile ends at {tileEnd.Value.X}.");
        Assert.True(textEnd.Value.Y <= tileEnd.Value.Y + 1);
        Assert.True(text.TranslatePoint(new Point(0, 0), window)!.Value.X >= tileOrigin!.Value.X - 1);
    }

    private static void Save(MainWindow window, string file)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.Equal(new PixelSize(800, 480), frame!.PixelSize);
        var root = RepoRoot();
        var destination = Path.Combine(root, "artifacts", file);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        frame.Save(destination);
        var artifacts = "/opt/cursor/artifacts";
        if (Directory.Exists(artifacts))
            File.Copy(destination, Path.Combine(artifacts, file), overwrite: true);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Hydroponics.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find Hydroponics.slnx above the test output.");
    }
}
