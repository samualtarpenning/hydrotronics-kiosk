using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Configuration;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.Preferences;
using Hydroponics.App.Threading;
using Hydroponics.App.Video;
using Hydroponics.App.ViewModels;
using Microsoft.Extensions.Options;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hydroponics.App;

public static class AppHost
{
    private static readonly object Gate = new();

    public static IHost? Instance { get; private set; }

    public static IHost EnsureStarted(string[]? args = null)
    {
        lock (Gate)
        {
            if (Instance != null)
                return Instance;

            var host = Create(args ?? []);
            host.Start();
            Instance = host;
            return host;
        }
    }

    public static IHost Create(string[] args)
    {
        // The generic host defaults to Production, which would turn the mock off via
        // appsettings.Production.json. Desktop and tests stay on Development unless
        // DOTNET_ENVIRONMENT is set. The Pi unit sets Production.
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        if (string.IsNullOrWhiteSpace(environment))
            environment = "Development";

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = environment
        });

        builder.Configuration.Add<HydroponicsEnvironmentAliasSource>(_ => { });
        var airRules = new AirQualityRules();
        builder.Configuration.GetSection("Hydroponics:AirQuality").Bind(airRules);
        AirQualityReading.UseRules(airRules);
        builder.Logging.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.TimestampFormat = "HH:mm:ss ";
        });

        builder.Services.AddHydroponicsClients(builder.Configuration);
        builder.Services.AddSingleton<IServerClock, ServerClock>();
        builder.Services.AddSingleton<IUnitPreferences, ConfiguredUnitPreferences>();
        builder.Services.AddSingleton<IUiThread, AvaloniaUiThread>();
        builder.Services.AddSingleton<TopBarViewModel>();
        builder.Services.AddSingleton<HomeViewModel>();
        builder.Services.AddSingleton<TrendsViewModel>();
        builder.Services.AddSingleton<ControlsViewModel>();
        builder.Services.AddSingleton<IVideoFrameDecoder, AvaloniaJpegDecoder>();
        builder.Services.AddSingleton<VideoViewModel>(provider => new VideoViewModel(
            provider.GetRequiredService<TopBarViewModel>(),
            provider.GetRequiredService<Hydroponics.Core.Api.IHydroponicsApi>(),
            provider.GetRequiredService<Hydroponics.ApiClient.Camera.ICameraStreamClient>(),
            provider.GetRequiredService<IUiThread>(),
            provider.GetRequiredService<IVideoFrameDecoder>(),
            provider.GetRequiredService<IServerClock>(),
            provider.GetRequiredService<IOptions<HydroponicsClientOptions>>().Value));
        builder.Services.AddSingleton<AlarmsViewModel>();
        builder.Services.AddSingleton<SystemViewModel>();
        builder.Services.AddSingleton<ProfileEditorViewModel>();
        builder.Services.AddSingleton<CalibrationViewModel>();
        builder.Services.AddSingleton<CalibrationWizardViewModel>();
        builder.Services.AddSingleton<INavigationService, NavigationService>();
        builder.Services.AddSingleton<ShellViewModel>();
        builder.Services.AddSingleton(new ScreenRefreshOptions());
        builder.Services.AddSingleton<ScreenSession>();
        return builder.Build();
    }
}
