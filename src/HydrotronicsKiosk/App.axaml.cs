using System.Text.Json;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HydrotronicsKiosk.Services;
using HydrotronicsKiosk.ViewModels;
using HydrotronicsKiosk.Views;

namespace HydrotronicsKiosk;

public partial class App : Application
{
    public static bool Windowed { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var (view, windowed) = ReadArgs(desktop.Args ?? []);
            Windowed = windowed;

            // BaseUrl is reserved for the server Pi. This build only displays it.
            var baseUrl = LoadBaseUrl();
            var client = new MockGardenClient();
            client.Start();
            var vm = new MainViewModel(client, baseUrl, view);

            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.ShutdownRequested += (_, _) =>
            {
                vm.Dispose();
                client.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static (string View, bool Windowed) ReadArgs(string[] args)
    {
        var view = "home";
        var windowed = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--windowed":
                    windowed = true;
                    break;
                case "--view" when i + 1 < args.Length:
                    view = args[++i].Trim().ToLowerInvariant();
                    break;
            }
        }

        if (view is not ("home" or "level" or "system"))
            view = "home";

        return (view, windowed);
    }

    private static string LoadBaseUrl()
    {
        const string fallback = "http://192.168.4.2:5080";
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("Garden", out var garden)
                && garden.TryGetProperty("BaseUrl", out var url))
            {
                var text = url.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                    return text;
            }
        }
        catch (IOException)
        {
        }
        catch (JsonException)
        {
        }

        return fallback;
    }
}
