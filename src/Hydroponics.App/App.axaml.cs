using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Hydroponics.App.Boot;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;
using Hydroponics.Core.Api;
using Microsoft.Extensions.DependencyInjection;

namespace Hydroponics.App;

public partial class App : Application
{
    private CancellationTokenSource? _connectionLifetime;
    private ScreenSession? _session;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        var host = AppHost.Instance ?? throw new InvalidOperationException("AppHost.EnsureStarted must run before the UI starts.");
        var shell = host.Services.GetRequiredService<ShellViewModel>();
        var connection = host.Services.GetRequiredService<ILiveConnection>();
        var session = host.Services.GetRequiredService<ScreenSession>();
        _session = session;
        _connectionLifetime = new CancellationTokenSource();
        _ = connection.StartAsync(_connectionLifetime.Token);
        _ = session.LoadAsync(_connectionLifetime.Token);

        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                desktop.MainWindow = new MainWindow(shell);
                desktop.Exit += (_, _) => StopConnection(connection);
                break;
            case ISingleViewApplicationLifetime single:
                // DRM modeset scans out a cleared buffer. Put the ready sequence up before the
                // message loop so the first flip is that artwork, and build the shell only after
                // the sequence so Home's XAML is not part of the black gap.
                var boot = new BootRoot();
                single.MainView = boot;
                if (ApplicationLifetime is IControlledApplicationLifetime controlled)
                    controlled.Exit += (_, _) => StopConnection(connection);
                Dispatcher.UIThread.Post(
                    () => boot.Play(() => RevealShell(boot, shell)),
                    DispatcherPriority.Loaded);
                break;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void RevealShell(BootRoot boot, ShellViewModel shell)
    {
        boot.Handoff(new ShellView
        {
            DataContext = shell,
            Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.None)
        });
    }

    private void StopConnection(ILiveConnection connection)
    {
        _connectionLifetime?.Cancel();
        connection.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _session?.Dispose();
        _session = null;
        _connectionLifetime?.Dispose();
        _connectionLifetime = null;
    }
}
