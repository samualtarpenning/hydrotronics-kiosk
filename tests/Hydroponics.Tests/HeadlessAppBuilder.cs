using Avalonia;
using Avalonia.Headless;
using Hydroponics.App;

namespace Hydroponics.Tests;

public static class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        AppStartup.Mode = DisplayMode.Windowed;
        AppStartup.SoftwareRendering = false;
        AppHost.EnsureStarted();
        return AppBuilder.Configure<global::Hydroponics.App.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .WithInterFont()
            .LogToTrace();
    }
}
