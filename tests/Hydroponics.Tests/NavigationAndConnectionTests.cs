using Hydroponics.ApiClient.Mock;
using Hydroponics.ApiClient.SignalR;
using Hydroponics.App;
using Hydroponics.App.Navigation;
using Hydroponics.App.Preferences;
using Hydroponics.App.Threading;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hydroponics.Tests;

public class NavigationAndConnectionTests
{
    [Fact]
    public void Dock_starts_on_home_and_switches_pages()
    {
        var navigation = CreateNavigation();
        var shell = CreateShell(navigation, new MockLiveConnection(new MockHydroponicsApi(new ManualClock())));

        Assert.IsType<HomeViewModel>(shell.CurrentPage);
        Assert.True(shell.IsHomeSelected);
        Assert.Equal("°F", shell.TemperatureUnitLabel);
        Assert.Equal("Offline", shell.ConnectionLabel);

        shell.IsTrendsSelected = true;
        Assert.IsType<TrendsViewModel>(shell.CurrentPage);
        Assert.True(shell.IsTrendsSelected);
        Assert.False(shell.IsHomeSelected);

        shell.IsControlsSelected = true;
        Assert.IsType<ControlsViewModel>(shell.CurrentPage);

        navigation.Navigate(NavigationKeys.Video);
        Assert.IsType<VideoViewModel>(shell.CurrentPage);
        Assert.Equal(NavigationKeys.Video, navigation.CurrentKey);

        shell.IsAlarmsSelected = true;
        Assert.IsType<AlarmsViewModel>(shell.CurrentPage);

        shell.IsHomeSelected = true;
        Assert.IsType<HomeViewModel>(shell.CurrentPage);
        Assert.Equal(NavigationKeys.All, navigation.Keys);
    }

    [Fact]
    public void Unknown_dock_key_is_rejected()
    {
        var navigation = CreateNavigation();

        var error = Assert.Throws<ArgumentException>(() => navigation.Navigate("settings"));
        Assert.Equal(NavigationKeys.Home, navigation.CurrentKey);
        Assert.Contains("settings", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shell_shows_mock_connection_state()
    {
        var live = new MockLiveConnection(new MockHydroponicsApi(new ManualClock()));
        var shell = CreateShell(
            CreateNavigation(),
            live);

        Assert.True(shell.IsDisconnected);

        await live.StartAsync(CancellationToken.None);
        Assert.Equal(LiveConnectionState.Connected, live.State);
        Assert.Equal("Connected", shell.ConnectionLabel);
        Assert.True(shell.IsConnected);

        live.SimulateState(LiveConnectionState.Reconnecting);
        Assert.Equal("Reconnecting", shell.ConnectionLabel);
        Assert.True(shell.IsReconnecting);

        await live.StopAsync(CancellationToken.None);
        Assert.Equal(LiveConnectionState.Disconnected, live.State);
        Assert.Equal("Offline", shell.ConnectionLabel);
    }

    [Theory]
    [InlineData(HubConnectionState.Disconnected, LiveConnectionState.Disconnected)]
    [InlineData(HubConnectionState.Connected, LiveConnectionState.Connected)]
    [InlineData(HubConnectionState.Connecting, LiveConnectionState.Connecting)]
    [InlineData(HubConnectionState.Reconnecting, LiveConnectionState.Reconnecting)]
    public void Hub_state_maps_onto_the_status_bar(HubConnectionState hub, LiveConnectionState live)
    {
        Assert.Equal(live, HubConnectionStateMapper.Map(hub));
    }

    [Fact]
    public void Desktop_is_windowed_and_a_headless_pi_defaults_to_drm()
    {
        var desktop = DisplayModeResolver.Resolve([], display: ":0", wayland: null, isLinux: true);
        Assert.Equal(DisplayMode.Windowed, desktop.Mode);

        var kiosk = DisplayModeResolver.Resolve([], display: null, wayland: null, isLinux: true);
        Assert.Equal(DisplayMode.Drm, kiosk.Mode);

        var fallback = DisplayModeResolver.Resolve(["--x11", "--drm"], display: null, wayland: null, isLinux: true);
        Assert.Equal(DisplayMode.X11Fullscreen, fallback.Mode);

        var forcedWindow = DisplayModeResolver.Resolve(["--windowed"], display: null, wayland: null, isLinux: true);
        Assert.Equal(DisplayMode.Windowed, forcedWindow.Mode);

        var card = DisplayModeResolver.Resolve(["--drm", "--drm-card", "/dev/dri/card1", "--software"], ":0", null, true);
        Assert.Equal(DisplayMode.Drm, card.Mode);
        Assert.Equal("/dev/dri/card1", card.DrmCard);
        Assert.True(card.SoftwareRendering);
    }

    private static NavigationService CreateNavigation()
    {
        var chrome = new TopBarViewModel();
        return new NavigationService(
            new HomeViewModel(),
            new TrendsViewModel(chrome),
            new ControlsViewModel(chrome),
            TestVideo.Create(chrome),
            new AlarmsViewModel(chrome),
            new SystemViewModel(),
            new ProfileEditorViewModel(),
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            chrome);
    }

    private static ShellViewModel CreateShell(INavigationService navigation, MockLiveConnection live)
    {
        var chrome = new TopBarViewModel();
        return new(navigation, live, new FixedUnits(), new InlineUiThread(), new HomeViewModel(), new SystemViewModel(), new ProfileEditorViewModel(), chrome);
    }

    private sealed class FixedUnits : IUnitPreferences
    {
        public TemperatureUnit TemperatureUnit => TemperatureUnit.Fahrenheit;
    }
}
