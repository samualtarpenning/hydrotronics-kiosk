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

namespace Hydroponics.Tests;

public class BootSplashTests
{
    [AvaloniaFact]
    public void Ready_sequence_is_the_designer_70_frames_at_40ms()
    {
        Assert.Equal(70, ReadyFrames.Count);
        Assert.Equal(40, ReadyFrames.FrameMilliseconds);
        using var first = ReadyFrames.Load(0);
        using var last = ReadyFrames.Load(69);
        Assert.Equal(new PixelSize(ReadyFrames.Width, ReadyFrames.Height), first.PixelSize);
        Assert.Equal(new PixelSize(ReadyFrames.Width, ReadyFrames.Height), last.PixelSize);
    }

    [AvaloniaFact]
    public void Splash_renders_the_designer_frames_at_800x480()
    {
        var boot = new BootRoot();
        var window = new Window
        {
            SystemDecorations = SystemDecorations.None,
            Width = 800,
            Height = 480,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            Content = boot,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        for (var index = 0; index < ReadyFrames.Count; index++)
        {
            boot.Show(index);
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.Equal(new PixelSize(800, 480), frame!.PixelSize);
            using var expected = ReadyFrames.Load(index);
            Assert.Equal(0, MismatchedPixels(frame, expected));

            if (index is 0 or 35 or 69)
                SaveFrame(frame, $"boot-ready-{index:000}.png");
        }
    }

    private static void SaveFrame(Bitmap frame, string name)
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
        if (actualLock.Size != expectedLock.Size)
            return int.MaxValue;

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
                var (ar, ag, ab, aa) = Channels(actualRow, ia, swapActual);
                var (er, eg, eb, ea) = Channels(expectedRow, ia, swapExpected);
                if (ar != er || ag != eg || ab != eb || aa != ea)
                    mismatch++;
            }
        }

        return mismatch;
    }

    private static (byte R, byte G, byte B, byte A) Channels(byte[] row, int index, bool rgba) =>
        rgba
            ? (row[index], row[index + 1], row[index + 2], row[index + 3])
            : (row[index + 2], row[index + 1], row[index], row[index + 3]);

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
