using Avalonia;
using Avalonia.LinuxFramebuffer;
using Avalonia.Media;
using Avalonia.Skia;
using Avalonia.X11;

namespace Hydroponics.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var choice = DisplayModeResolver.FromEnvironment(args);
        AppStartup.Apply(choice);
        var host = AppHost.EnsureStarted(args);
        var builder = BuildAvaloniaApp();

        try
        {
            if (choice.Mode == DisplayMode.Drm)
            {
                return builder.StartLinuxDrm(
                    args,
                    card: choice.DrmCard,
                    connectorsForceProbe: false,
                    options: new DrmOutputOptions
                    {
                        Scaling = 1,
                        VideoMode = new PixelSize(800, 480)
                    });
            }

            return builder.StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            host.StopAsync().GetAwaiter().GetResult();
            if (host is IAsyncDisposable asyncDisposable)
                asyncDisposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
            else
                host.Dispose();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .WithInterFont()
            .LogToTrace()
            .With(new SkiaOptions
            {
                // Keep the GPU resource cache small. The Pi has little memory and the UI is mostly static.
                MaxGpuResourceSizeBytes = 32L * 1024 * 1024
            });

        if (AppStartup.Mode == DisplayMode.Drm)
        {
            return builder.With(new LinuxFramebufferPlatformOptions
            {
                Fps = 30
            });
        }

        builder = builder.UsePlatformDetect();
        if (AppStartup.SoftwareRendering)
        {
            builder = builder.With(new X11PlatformOptions
            {
                RenderingMode = [X11RenderingMode.Software]
            });
        }

        return builder;
    }
}
