using Avalonia.Controls;
using Avalonia.Input;
using Hydroponics.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Hydroponics.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
        : this(RequireShell())
    {
    }

    public MainWindow(ShellViewModel shell)
    {
        DataContext = shell;
        InitializeComponent();
        ApplyDisplayMode();
    }

    private static ShellViewModel RequireShell()
    {
        var host = AppHost.Instance ?? throw new InvalidOperationException("AppHost.EnsureStarted must run before the window is created.");
        return host.Services.GetRequiredService<ShellViewModel>();
    }

    private void ApplyDisplayMode()
    {
        if (AppStartup.Mode != DisplayMode.X11Fullscreen)
        {
            Width = 800;
            Height = 480;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        SystemDecorations = SystemDecorations.None;
        WindowState = WindowState.FullScreen;
        CanResize = false;
        Topmost = true;
        Cursor = new Cursor(StandardCursorType.None);
    }
}
