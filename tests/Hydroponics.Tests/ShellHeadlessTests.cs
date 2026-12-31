using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hydroponics.ApiClient.Camera;
using Hydroponics.App;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hydroponics.Tests;

public class ShellHeadlessTests
{
    [AvaloniaFact]
    public async Task Shell_renders_at_800x480()
    {
        var services = AppHost.Instance!.Services;
        var shell = services.GetRequiredService<ShellViewModel>();
        var session = services.GetRequiredService<ScreenSession>();
        var navigation = services.GetRequiredService<INavigationService>();
        navigation.Navigate(NavigationKeys.Home);
        await session.LoadAsync();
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

        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        SavePng(frame, "home-800x480.png");

        Assert.True(frame.Size.Width == 800 && frame.Size.Height == 480, $"Frame was {frame.Size.Width}x{frame.Size.Height}.");

        var labels = Texts(window);
        Assert.Contains("Home", labels);
        Assert.Contains("Trends", labels);
        Assert.Contains("Controls", labels);
        Assert.Contains("Video", labels);
        Assert.Contains("Alarms", labels);
        Assert.Contains("System", labels);
        Assert.Contains("Not installed", labels);
        Assert.Contains("Air quality", labels);
        Assert.Contains("Near usual", labels);
        Assert.Contains("CO₂", labels);
        Assert.DoesNotContain(labels, text => text?.Contains("warnings", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(labels, text => text?.Contains('°') == true || text?.Contains("°F", StringComparison.Ordinal) == true);

        navigation.Navigate(NavigationKeys.Trends, "humidity");
        await session.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        SavePng(window.CaptureRenderedFrame()!, "trends-800x480.png");
        await Capture(window, navigation, session, "controls", "controls-800x480.png");
        await Capture(window, navigation, session, "video", "video-800x480.png");
        SavePng(window.CaptureRenderedFrame()!, "video-live-800x480.png");
        await CaptureOfflineVideo(window, navigation);
        navigation.Navigate(NavigationKeys.Controls);
        await session.UseScenarioAsync("startup");
        Dispatcher.UIThread.RunJobs();
        SavePng(window.CaptureRenderedFrame()!, "controls-startup-800x480.png");
        await session.UseScenarioAsync("held");
        Dispatcher.UIThread.RunJobs();
        SavePng(window.CaptureRenderedFrame()!, "controls-held-800x480.png");
        await session.UseScenarioAsync("home");
        Dispatcher.UIThread.RunJobs();
        var alarms = services.GetRequiredService<AlarmsViewModel>();
        Assert.Equal(2, alarms.ActiveCount);
        Assert.Equal(4, alarms.Visible.Count);
        await Capture(window, navigation, session, "alarms", "alarms-800x480.png");
        await Capture(window, navigation, session, "system", "system-800x480.png");
        var systemLabels = Texts(window);
        Assert.Contains("CONNECTION", systemLabels);
        Assert.Contains("SERVER RUNTIME", systemLabels);
        Assert.Contains("CLOCK & NTP SYNC", systemLabels);
        Assert.Contains("CPU · SERVER", systemLabels);
        Assert.Contains("MEMORY · SERVER", systemLabels);
        Assert.Contains("DISK · SERVER", systemLabels);
        Assert.Contains("Hardware & devices", systemLabels);
        Assert.Contains("Network & topology", systemLabels);
        Assert.Contains("Home", systemLabels);
        Assert.Contains("Trends", systemLabels);
        Assert.Contains("Controls", systemLabels);
        Assert.Contains("Video", systemLabels);
        Assert.Contains("Alarms", systemLabels);
        Assert.Contains("System", systemLabels);
        Assert.DoesNotContain(systemLabels, text => text?.Contains("ESP8266", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(systemLabels, text => text?.Contains("SignalR", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(systemLabels, text => text?.Contains("Cloudflare", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(systemLabels, text => text?.Contains("tent", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain("ALERT HISTORY:", systemLabels);
        Assert.Contains("Greenhouse · −52 dBm", systemLabels);
        Assert.Contains("Live updates · Live", systemLabels);
        Assert.Contains("v1.1.0", systemLabels);
        Assert.Contains("v4.0.0", systemLabels);
        var clipped = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => !string.IsNullOrWhiteSpace(block.Text) && block.IsEffectivelyVisible)
            .Where(block =>
            {
                var needed = block.DesiredSize.Width - block.Margin.Left - block.Margin.Right;
                return block.Bounds.Width + 0.5 < needed;
            })
            .Select(block => $"{block.Text} ({block.Bounds.Width:0.0} < {block.DesiredSize.Width:0.0})")
            .ToList();
        Assert.True(clipped.Count == 0, "System text was clipped: " + string.Join("; ", clipped));
        var editTime = window.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => Avalonia.Automation.AutomationProperties.GetName(button) == "Edit system time");
        Assert.NotNull(editTime);
        Assert.True(editTime!.Bounds.Width >= 48 && editTime.Bounds.Height >= 48);
        await Capture(window, navigation, session, "profiles", "profiles-800x480.png");
        await Capture(window, navigation, session, "calibration", "calibration-800x480.png");
        await Capture(window, navigation, session, "calibrationWizard", "calibration-wizard-800x480.png");

        using var buffer = frame.Lock();
        var pixel = new byte[4];
        Marshal.Copy(buffer.Address, pixel, 0, 4);
        Assert.True(pixel[3] > 200 && pixel[0] < 80 && pixel[1] < 80 && pixel[2] < 80,
            $"Corner pixel BGRA was {pixel[0]},{pixel[1]},{pixel[2]},{pixel[3]}.");
    }

    private static async Task Capture(MainWindow window, INavigationService navigation, ScreenSession session, string key, string file)
    {
        navigation.Navigate(key);
        await session.LoadAsync();
        if (key == "system")
        {
            var live = AppHost.Instance!.Services.GetRequiredService<Hydroponics.Core.Api.ILiveConnection>();
            var system = AppHost.Instance.Services.GetRequiredService<SystemViewModel>();
            if (live.State != Hydroponics.Core.Connection.LiveConnectionState.Connected)
                await live.StartAsync(CancellationToken.None);
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline && live.State != Hydroponics.Core.Connection.LiveConnectionState.Connected)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(20);
            }

            system.ApplyLiveConnection(live.State);
        }

        if (key == "video")
        {
            var video = AppHost.Instance!.Services.GetRequiredService<VideoViewModel>();
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline && (video.ViewportState != VideoViewportState.Live || !video.HasFrame))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(20);
            }
        }

        Dispatcher.UIThread.RunJobs();
        SavePng(window.CaptureRenderedFrame()!, file);
        if (key == "video")
        {
            var labels = Texts(window);
            Assert.Contains("Home", labels);
            Assert.Contains("Video", labels);
            Assert.Contains("Garden now", labels);
            Assert.DoesNotContain("Tent now", labels);
            Assert.DoesNotContain("LIVE", labels);
            Assert.DoesNotContain("STALLED", labels);
            Assert.DoesNotContain("Capture still", labels);
            Assert.DoesNotContain("Full screen", labels);
            Assert.DoesNotContain("Tent Cam · Local", labels);
            Assert.DoesNotContain("Garden Cam · Local", labels);
            Assert.DoesNotContain(labels, text => text?.Contains("Updated", StringComparison.OrdinalIgnoreCase) == true);
            Assert.Contains(labels, text => text?.Contains("°F", StringComparison.Ordinal) == true || text == "72.4");
            Assert.DoesNotContain(labels, text => text?.Contains("SignalR", StringComparison.OrdinalIgnoreCase) == true);
            Assert.DoesNotContain(labels, text => text?.Contains("Cloudflare", StringComparison.OrdinalIgnoreCase) == true);
            var capture = window.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(button => Avalonia.Automation.AutomationProperties.GetName(button) == "Capture still");
            Assert.NotNull(capture);
            Assert.True(capture.IsVisible);
            Assert.Equal(56, capture.Bounds.Width);
            Assert.Equal(56, capture.Bounds.Height);
        }
    }

    private static async Task CaptureOfflineVideo(MainWindow window, INavigationService navigation)
    {
        var mock = AppHost.Instance!.Services.GetRequiredService<MockCameraStreamClient>();
        var video = AppHost.Instance.Services.GetRequiredService<VideoViewModel>();
        mock.Offline = true;
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline && video.ViewportState is not (VideoViewportState.Offline or VideoViewportState.Unavailable))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(20);
            }

            Dispatcher.UIThread.RunJobs();
            SavePng(window.CaptureRenderedFrame()!, "video-offline-800x480.png");
            var labels = Texts(window);
            Assert.Contains("Camera offline", labels);
            Assert.Contains("Garden now", labels);
            Assert.DoesNotContain("Retry", labels);
            Assert.DoesNotContain("OFFLINE", labels);
            Assert.DoesNotContain("Tent now", labels);
            Assert.DoesNotContain("Check the camera power and network", labels);
        }
        finally
        {
            mock.Offline = false;
            video.Retry();
        }

        await Task.CompletedTask;
    }

    private static List<string?> Texts(MainWindow window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();

    private static void SavePng(WriteableBitmap frame, string file)
    {
        var root = RepoRoot();
        var destination = Path.Combine(root, "artifacts", file);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using (var stream = File.Create(destination))
            frame.Save(stream);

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
