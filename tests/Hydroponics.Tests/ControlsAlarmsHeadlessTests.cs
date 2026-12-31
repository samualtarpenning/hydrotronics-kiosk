using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Hydroponics.App.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Hydroponics.Tests;

public class ControlsAlarmsHeadlessTests
{
    [AvaloniaFact]
    public async Task Controls_and_alarms_render_the_requested_800x480_states()
    {
        var services = AppHost.Instance!.Services;
        var shell = services.GetRequiredService<ShellViewModel>();
        var session = services.GetRequiredService<ScreenSession>();
        var navigation = services.GetRequiredService<INavigationService>();
        var controls = services.GetRequiredService<ControlsViewModel>();
        var alarms = services.GetRequiredService<AlarmsViewModel>();
        var mock = services.GetRequiredService<MockHydroponicsApi>();

        try
        {
        navigation.Navigate(NavigationKeys.Controls);
        await session.LoadAsync();
        controls.SelectDeviceCommand.Execute("Fans");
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

        var controlsFrame = window.CaptureRenderedFrame();
        Assert.NotNull(controlsFrame);
        Assert.Equal(800, controlsFrame.Size.Width);
        Assert.Equal(480, controlsFrame.Size.Height);
        SavePng(controlsFrame, "controls-fans-800x480.png");

        var labels = Texts(window);
        Assert.Contains("Fans", labels);
        Assert.Contains(controls.Lights.StateText, labels);
        Assert.Contains(controls.Pumps.StateText, labels);
        Assert.Contains(controls.Fans.StateText, labels);
        Assert.Contains(controls.Exhaust.StateText, labels);
        Assert.DoesNotContain("Alarms and fail-safes always override manual control.", labels);
        Assert.DoesNotContain(labels, text => text?.Contains("timer rules", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(labels, text => text?.Contains("continuous run", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(labels, text => text?.Contains("Manual override.", StringComparison.Ordinal) == true);
        Assert.All(
            new[] { controls.Lights.StateText, controls.Pumps.StateText, controls.Fans.StateText, controls.Exhaust.StateText },
            text => Assert.Matches("^(On|Off) · (Auto|Manual)$|^Held off$", text));

        foreach (var block in window.GetVisualDescendants().OfType<TextBlock>())
        {
            if (block.Text is "On · Auto" or "Off · Auto" or "On · Manual" or "Off · Manual" or "Held off")
            {
                Assert.Equal(Avalonia.Media.TextTrimming.None, block.TextTrimming);
                Assert.True(block.Bounds.Width + 0.5 >= block.DesiredSize.Width, $"Subtitle '{block.Text}' was clipped.");
                var row = block.FindAncestorOfType<Border>();
                Assert.NotNull(row);
                var badge = row!.GetVisualDescendants().OfType<Border>()
                    .FirstOrDefault(border => border.GetVisualDescendants().OfType<TextBlock>()
                        .Any(text => text.Text is "AUTO" || text.Text?.StartsWith("MANUAL", StringComparison.Ordinal) == true || text.Text == "Until Auto"));
                if (badge is not null && badge.IsEffectivelyVisible)
                {
                    var subtitleRight = block.TranslatePoint(new Avalonia.Point(block.Bounds.Width, 0), window)!.Value.X;
                    var badgeLeft = badge.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value.X;
                    Assert.True(subtitleRight <= badgeLeft + 0.5, $"Subtitle '{block.Text}' overlaps the mode badge.");
                }
            }
        }

        navigation.Navigate(NavigationKeys.Alarms);
        await session.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.True(alarms.HasSelection);

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous = alarms.Acknowledge;
        alarms.Acknowledge = async (_, token) => await release.Task.WaitAsync(token);
        var pending = alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline && !alarms.IsAcknowledgingSelected)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Assert.True(alarms.IsAcknowledgingSelected);
        await AdvanceSpinnerAsync(window);
        var busyFrame = window.CaptureRenderedFrame();
        Assert.NotNull(busyFrame);
        SavePng(busyFrame, "alarms-acknowledge-busy-800x480.png");
        Assert.Contains("Working…", Texts(window));
        Assert.DoesNotContain(Texts(window), text => text?.Contains("Acknowledging", StringComparison.Ordinal) == true);

        var acknowledge = window.GetVisualDescendants().OfType<Button>()
            .First(button => button.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Working…")
                && button.Bounds.Height >= 56);
        Assert.False(acknowledge.IsEnabled);
        Assert.Equal(56, acknowledge.Bounds.Height);
        var busyLabel = acknowledge.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "Working…");
        Assert.True(busyLabel.Bounds.Width + 0.5 >= busyLabel.DesiredSize.Width, "Acknowledge label was clipped.");
        var spinner = acknowledge.GetVisualDescendants().OfType<ArcSpinner>().Single(item => item.IsVisible);
        Assert.True(spinner.Angle is > 40 and < 360, "Spinner was not captured mid-rotation.");

        release.TrySetResult();
        await pending;
        alarms.Acknowledge = previous;
        Dispatcher.UIThread.RunJobs();

        var releaseAll = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var previousAll = alarms.AcknowledgeAllAlarms;
        alarms.AcknowledgeAllAlarms = async token => await releaseAll.Task.WaitAsync(token);
        var pendingAll = alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        var allDeadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < allDeadline && !alarms.IsAcknowledgingAll)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Assert.True(alarms.IsAcknowledgingAll);
        await AdvanceSpinnerAsync(window);
        var busyAllFrame = window.CaptureRenderedFrame();
        Assert.NotNull(busyAllFrame);
        SavePng(busyAllFrame, "alarms-acknowledge-all-busy-800x480.png");
        var acknowledgeAll = window.GetVisualDescendants().OfType<Button>()
            .First(button => button.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Working…")
                && Math.Abs(button.Bounds.Width - 196) < 1);
        Assert.False(acknowledgeAll.IsEnabled);
        Assert.Equal(48, acknowledgeAll.Bounds.Height);
        var allLabel = acknowledgeAll.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "Working…");
        Assert.True(allLabel.Bounds.Width + 0.5 >= allLabel.DesiredSize.Width, "Acknowledge all label was clipped.");
        Assert.Contains(acknowledgeAll.GetVisualDescendants().OfType<ArcSpinner>(), item => item.IsVisible);

        releaseAll.TrySetResult();
        await pendingAll;
        alarms.AcknowledgeAllAlarms = previousAll;
        Dispatcher.UIThread.RunJobs();

        await alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        var emptyDeadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < emptyDeadline && (alarms.Visible.Count > 0 || alarms.HasSelection))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(alarms.Visible);
        Assert.False(alarms.HasSelection);
        var emptyState = window.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Text == "Select an alarm");
        Assert.True(emptyState.IsEffectivelyVisible);
        var acknowledged = window.GetVisualDescendants().OfType<TextBlock>()
            .First(block => block.Text == "Acknowledged");
        Assert.False(acknowledged.IsEffectivelyVisible);
        Assert.DoesNotContain(Texts(window), text => text == "Humidity high");
        var emptyFrame = window.CaptureRenderedFrame();
        Assert.NotNull(emptyFrame);
        SavePng(emptyFrame, "alarms-empty-800x480.png");

        }
        finally
        {
            mock.ResetAcknowledgements();
            await session.UseScenarioAsync("home");
        }
    }

    private static async Task AdvanceSpinnerAsync(MainWindow window)
    {
        var spinner = window.GetVisualDescendants().OfType<ArcSpinner>().First(item => item.IsEffectivelyVisible);
        var start = spinner.Angle;
        var deadline = DateTime.UtcNow.AddSeconds(1);
        while (DateTime.UtcNow < deadline && Math.Abs(spinner.Angle - start) < 1)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            await Task.Delay(40);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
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
