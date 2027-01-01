using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Hydroponics.App.Boot;
using Hydroponics.Core.Connection;

namespace Hydroponics.Tests;

public class BootSplashTests
{
    [AvaloniaFact]
    public void Loading_loop_is_50_frames_at_40ms()
    {
        Assert.Equal(50, LoadingFrames.Count);
        Assert.Equal(40, LoadingFrames.FrameMilliseconds);
        using var first = LoadingFrames.Load(0);
        using var last = LoadingFrames.Load(49);
        Assert.Equal(new PixelSize(800, 480), first.PixelSize);
        Assert.Equal(new PixelSize(800, 480), last.PixelSize);
    }

    [AvaloniaFact]
    public void Splash_opens_on_loading_000_and_captures_key_states()
    {
        var progress = new FakeProgress();
        var boot = new BootRoot(progress);
        var window = Show(boot);

        boot.Show(0);
        Dispatcher.UIThread.RunJobs();
        var start = window.CaptureRenderedFrame();
        Assert.NotNull(start);
        using var expected = LoadingFrames.Load(0);
        Assert.Equal(0, MismatchedPixels(start!, expected));
        Save(start!, "boot-starting-800x480.png");

        boot.ShowPreview("Connecting to garden controller", "Hydrotronics · v4.0.0", ready: false);
        Dispatcher.UIThread.RunJobs();
        Save(window.CaptureRenderedFrame()!, "boot-connecting-800x480.png");

        boot.Show(25);
        boot.ShowPreview("Connecting to garden controller", "Hydrotronics · v4.0.0", ready: false);
        Dispatcher.UIThread.RunJobs();
        Save(window.CaptureRenderedFrame()!, "boot-long-hold-800x480.png");

        boot.ShowPreview("Can't reach the garden controller · retrying", "Hydrotronics", ready: false);
        Dispatcher.UIThread.RunJobs();
        Save(window.CaptureRenderedFrame()!, "boot-unreachable-800x480.png");

        boot.ShowPreview("Ready", "Hydrotronics · v4.0.0", ready: true);
        Dispatcher.UIThread.RunJobs();
        Save(window.CaptureRenderedFrame()!, "boot-ready-800x480.png");

        window.Close();
    }

    private static Window Show(Control content)
    {
        var window = new Window
        {
            SystemDecorations = SystemDecorations.None,
            Width = 800,
            Height = 480,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Content = content,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Save(Bitmap frame, string name)
    {
        var destination = Path.Combine(RepoRoot(), "artifacts", name);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        frame.Save(destination);
        var artifacts = "/opt/cursor/artifacts";
        if (Directory.Exists(artifacts))
            File.Copy(destination, Path.Combine(artifacts, name), overwrite: true);
    }

    private static int MismatchedPixels(WriteableBitmap actual, Bitmap expected)
    {
        using var expectedPixels = new WriteableBitmap(expected.PixelSize, expected.Dpi, PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using (var preload = expectedPixels.Lock())
            expected.CopyPixels(preload, AlphaFormat.Unpremul);
        using var actualLock = actual.Lock();
        using var expectedLock = expectedPixels.Lock();
        var width = actualLock.Size.Width;
        var height = actualLock.Size.Height;
        var actualRow = new byte[actualLock.RowBytes];
        var expectedRow = new byte[expectedLock.RowBytes];
        var swapActual = actualLock.Format == PixelFormat.Rgba8888;
        var swapExpected = expectedLock.Format == PixelFormat.Rgba8888;
        var mismatch = 0;
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(actualLock.Address + y * actualLock.RowBytes, actualRow, 0, Math.Min(actualRow.Length, width * 4));
            Marshal.Copy(expectedLock.Address + y * expectedLock.RowBytes, expectedRow, 0, Math.Min(expectedRow.Length, width * 4));
            for (var x = 0; x < width; x++)
            {
                var ia = x * 4;
                var ar = swapActual ? actualRow[ia] : actualRow[ia + 2];
                var ag = actualRow[ia + 1];
                var ab = swapActual ? actualRow[ia + 2] : actualRow[ia];
                var er = swapExpected ? expectedRow[ia] : expectedRow[ia + 2];
                var eg = expectedRow[ia + 1];
                var eb = swapExpected ? expectedRow[ia + 2] : expectedRow[ia];
                if (ar != er || ag != eg || ab != eb)
                    mismatch++;
            }
        }

        return mismatch;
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

    private sealed class FakeProgress : IBootProgress
    {
        public LiveConnectionState LiveState { get; set; } = LiveConnectionState.Disconnected;
        public bool HasFirstData { get; set; }
        public string ServerVersionText { get; set; } = "—";
        public event EventHandler? Changed;
        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }
}
