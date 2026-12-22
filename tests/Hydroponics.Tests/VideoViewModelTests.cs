using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Camera;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.Threading;
using Hydroponics.App.Video;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

public class VideoViewModelTests
{
    [Fact]
    public void Prefers_local_stream_and_falls_back_to_the_proxy()
    {
        var config = new CameraConfigDto
        {
            Enabled = true,
            LocalStreamUrl = "http://192.168.1.135:8090/stream.mjpg",
            ProxyStreamUrl = "/api/camera/stream"
        };
        var endpoints = CameraStreamResolver.Resolve(config, new Uri("http://192.168.1.112:8080/"));
        Assert.Equal(2, endpoints.Count);
        Assert.Equal("http://192.168.1.135:8090/stream.mjpg", endpoints[0].Url.ToString());
        Assert.False(endpoints[0].SendApiKey);
        Assert.True(endpoints[0].IsLocal);
        Assert.Equal("http://192.168.1.112:8080/api/camera/stream", endpoints[1].Url.ToString());
        Assert.True(endpoints[1].SendApiKey);
    }

    [Fact]
    public void Disabled_camera_has_no_stream_endpoints()
    {
        var endpoints = CameraStreamResolver.Resolve(
            new CameraConfigDto { Enabled = false, LocalStreamUrl = "http://192.168.1.135:8090/stream.mjpg" },
            new Uri("http://192.168.1.112:8080/"));
        Assert.Empty(endpoints);
    }

    [Fact]
    public async Task Snapshot_capture_shows_confirmation_and_fullscreen_toggles()
    {
        var api = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 22, 18, 42, 0, TimeSpan.Zero)));
        var vm = Create(api);
        vm.SnapshotConfirmDelay = TimeSpan.Zero;
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live);

        Assert.True(vm.CanCapture);
        await vm.CaptureStillCommand.ExecuteAsync(null);
        Assert.Equal("Capture still", vm.CaptureLabel);

        vm.ToggleFullScreenCommand.Execute(null);
        Assert.True(vm.IsFullScreen);
        Assert.False(vm.ShowTabBar);
        vm.ExitFullScreenCommand.Execute(null);
        Assert.False(vm.IsFullScreen);

        vm.SetVisible(false);
        Assert.False(vm.IsStreaming);
        vm.Dispose();
    }

    [Fact]
    public void Telemetry_and_lights_follow_home_and_actuator_events()
    {
        var vm = Create(new MockHydroponicsApi());
        var home = new HomeViewModel();
        home.Temperature.ValueText = "72.4";
        home.Temperature.UnitText = "°F";
        home.Temperature.StatusText = "OK";
        home.Temperature.IsOk = true;
        home.Humidity.ValueText = "81";
        home.Humidity.StatusText = "HIGH";
        home.Humidity.IsWarning = true;
        home.Vpd.ValueText = "0.52";
        home.Ph.ValueText = "5.9";
        home.Lights.IsOn = true;
        home.Lights.IsManual = false;
        vm.ApplyTelemetryFromHome(home);

        Assert.Equal("72.4", vm.Temperature.ValueText);
        Assert.Equal("81", vm.Humidity.ValueText);
        Assert.Equal("HIGH", vm.Humidity.StatusText);
        Assert.Equal("0.52", vm.Vpd.ValueText);
        Assert.Equal("5.9", vm.Ph.ValueText);
        Assert.Equal("On", vm.LightsStateText);
        Assert.Equal("AUTO", vm.LightsModeText);

        vm.ApplyActuator(new ActuatorDto { Kind = "lights", On = false, Mode = "manual" });
        Assert.Equal("Off", vm.LightsStateText);
        Assert.Equal("MANUAL", vm.LightsModeText);
        vm.Dispose();
    }

    [Fact]
    public void ActuatorStateChanged_updates_all_four_relays_on_home_and_controls()
    {
        var chrome = new TopBarViewModel();
        var home = new HomeViewModel();
        var controls = new ControlsViewModel(chrome);
        var video = Create(new MockHydroponicsApi(), chrome);

        ScreenMapper.ApplyActuatorPayload(new ActuatorDto { Kind = "lights", On = true, Mode = "auto" }, home, controls);
        ScreenMapper.ApplyActuatorPayload(new ActuatorDto { Kind = "pump", On = true, Mode = "manual" }, home, controls);
        ScreenMapper.ApplyActuatorPayload(new ActuatorDto { Kind = "fan", On = false, Mode = "auto" }, home, controls);
        ScreenMapper.ApplyActuatorPayload(new ActuatorDto { Kind = "exhaust", On = true, Mode = "auto" }, home, controls);
        video.ApplyTelemetryFromHome(home);
        video.ApplyActuator(new ActuatorDto { Kind = "light", On = true, Mode = "auto" });

        Assert.True(home.Lights.IsOn);
        Assert.True(controls.Lights.IsOn);
        Assert.True(home.Pumps.IsOn);
        Assert.True(controls.Pumps.IsManual);
        Assert.False(home.Fans.IsOn);
        Assert.True(home.Exhaust.IsOn);
        Assert.Equal("On", video.LightsStateText);
        video.Dispose();
    }

    [Fact]
    public void Six_tab_navigation_includes_video_between_controls_and_alarms()
    {
        Assert.Equal(
            [NavigationKeys.Home, NavigationKeys.Trends, NavigationKeys.Controls, NavigationKeys.Video, NavigationKeys.Alarms, NavigationKeys.System],
            NavigationKeys.All.Take(6).ToArray());

        var chrome = new TopBarViewModel();
        var video = TestVideo.Create(chrome);
        var navigation = new NavigationService(
            new HomeViewModel(),
            new TrendsViewModel(chrome),
            new ControlsViewModel(chrome),
            video,
            new AlarmsViewModel(chrome),
            new SystemViewModel(),
            new ProfileEditorViewModel(),
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            chrome);

        navigation.Navigate(NavigationKeys.Video);
        Assert.IsType<VideoViewModel>(navigation.CurrentPage);
        chrome.SelectedKey = navigation.CurrentKey;
        Assert.True(chrome.IsVideoSelected);
        Assert.False(chrome.IsControlsSelected);
        video.Dispose();
    }

    private static VideoViewModel Create(MockHydroponicsApi api, TopBarViewModel? chrome = null) =>
        new(
            chrome ?? new TopBarViewModel(),
            api,
            new MockCameraStreamClient(),
            new InlineUiThread(),
            new NullVideoFrameDecoder(),
            new ServerClock(),
            new HydroponicsClientOptions { BaseUrl = "http://192.168.1.112:8080" });

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            await Task.Delay(20);
        }

        Assert.True(condition());
    }
}
