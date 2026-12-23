using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Camera;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.Threading;
using Hydroponics.App.Video;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;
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
    public void Tunnel_and_off_network_stream_urls_are_skipped()
    {
        var endpoints = CameraStreamResolver.Resolve(
            new CameraConfigDto
            {
                Enabled = true,
                LocalStreamUrl = "https://tent-cam.trycloudflare.com/stream.mjpg",
                ProxyStreamUrl = "https://camera.example.trycloudflare.com/api/camera/stream"
            },
            new Uri("http://192.168.1.112:8080/"));
        Assert.Single(endpoints);
        Assert.Equal("http://192.168.1.112:8080/api/camera/stream", endpoints[0].Url.ToString());
        Assert.DoesNotContain(endpoints, item => item.Url.Host.Contains("cloudflare", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Reconnect_backoff_caps_at_ten_seconds()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(250), HttpCameraStreamClient.Backoff(0));
        Assert.Equal(TimeSpan.FromSeconds(1), HttpCameraStreamClient.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(2), HttpCameraStreamClient.Backoff(2));
        Assert.Equal(TimeSpan.FromSeconds(5), HttpCameraStreamClient.Backoff(3));
        Assert.Equal(TimeSpan.FromSeconds(10), HttpCameraStreamClient.Backoff(4));
        Assert.Equal(TimeSpan.FromSeconds(10), HttpCameraStreamClient.Backoff(9));
    }

    [Fact]
    public async Task Snapshot_capture_shows_checkmark_and_disables_while_saving()
    {
        var api = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 22, 18, 42, 0, TimeSpan.Zero)));
        var vm = Create(api);
        vm.SnapshotConfirmDelay = TimeSpan.FromMilliseconds(40);
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live && vm.HasFrame);

        Assert.True(vm.CanCapture);
        Assert.True(vm.ShowCaptureIdle);
        var capture = vm.CaptureStillCommand.ExecuteAsync(null);
        await WaitUntil(() => vm.ShowCaptureSuccess);
        Assert.False(vm.CanCapture);
        Assert.False(vm.ShowCaptureIdle);
        await capture;
        Assert.True(vm.ShowCaptureIdle);
        Assert.False(vm.ShowCaptureSuccess);
        Assert.True(vm.CanCapture);

        vm.SetVisible(false);
        Assert.False(vm.IsStreaming);
        vm.Dispose();
    }

    [Fact]
    public async Task Snapshot_failure_tints_the_button_without_raw_error_text()
    {
        var vm = Create(new FailingSnapshotApi());
        vm.SnapshotConfirmDelay = TimeSpan.FromMilliseconds(40);
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live && vm.HasFrame);

        var capture = vm.CaptureStillCommand.ExecuteAsync(null);
        await WaitUntil(() => vm.ShowCaptureError);
        Assert.False(vm.CanCapture);
        Assert.DoesNotContain("HTTP", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        await capture;
        Assert.True(vm.ShowCaptureIdle);
        Assert.False(vm.ShowCaptureError);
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
        home.Humidity.UnitText = "%";
        home.Humidity.StatusText = "HIGH";
        home.Humidity.IsWarning = true;
        home.Vpd.ValueText = "0.52";
        home.Ph.ValueText = "5.9";
        home.Lights.IsOn = true;
        home.Lights.IsManual = false;
        vm.ApplyTelemetryFromHome(home);

        Assert.Equal("72.4", vm.Temperature.ValueText);
        Assert.Equal("°F", vm.Temperature.UnitText);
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
    public void Uninstalled_and_stale_sensors_use_friendly_copy()
    {
        var vm = Create(new MockHydroponicsApi());
        var home = new HomeViewModel();
        home.Ph.IsInstalled = false;
        home.Vpd.IsOffline = true;
        home.Vpd.ValueText = "—";
        home.Vpd.StatusText = "OFFLINE";
        vm.ApplyTelemetryFromHome(home);

        Assert.Equal("Not installed", vm.Ph.ValueText);
        Assert.False(vm.Ph.IsInstalled);
        Assert.Equal("—", vm.Vpd.ValueText);
        Assert.True(vm.Vpd.IsOffline);
        vm.Dispose();
    }

    [Fact]
    public void Live_readings_convert_celsius_and_mark_stale_values()
    {
        var home = new HomeViewModel();
        ScreenMapper.ApplyLiveReadings(new CurrentReadings
        {
            Metrics =
            [
                new MetricReading { Metric = MetricId.Temperature, Value = 22.444, Installed = true, Quality = ReadingQuality.Ok },
                new MetricReading { Metric = MetricId.Humidity, Value = 81, Installed = true, Quality = ReadingQuality.Stale },
                new MetricReading { Metric = MetricId.Ph, Installed = false, Quality = ReadingQuality.NotInstalled }
            ]
        }, home);

        Assert.Equal("72.4", home.Temperature.ValueText);
        Assert.Equal("—", home.Humidity.ValueText);
        Assert.True(home.Humidity.IsOffline);
        Assert.False(home.Ph.IsInstalled);
    }

    [Fact]
    public async Task Connecting_live_stalled_and_offline_states_use_friendly_copy()
    {
        var stream = new MockCameraStreamClient { FrameInterval = TimeSpan.FromMilliseconds(30) };
        var vm = Create(new MockHydroponicsApi(), stream: stream);
        vm.StallAfter = TimeSpan.FromMilliseconds(40);
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live);
        Assert.True(vm.CanCapture);
        Assert.DoesNotContain("SignalR", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cloudflare", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);

        stream.StallAfterFirstFrame = true;
        vm.StallAfter = TimeSpan.FromMilliseconds(20);
        vm.Retry();
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live && vm.HasFrame);
        await Task.Delay(80);
        vm.Tick();
        Assert.True(vm.HasFrame);
        Assert.DoesNotContain("HTTP", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", vm.CameraDiagnostic, StringComparison.OrdinalIgnoreCase);

        stream.StallAfterFirstFrame = false;
        stream.Offline = true;
        vm.Retry();
        await WaitUntil(() => vm.ViewportState is VideoViewportState.Offline or VideoViewportState.Unavailable);
        Assert.Equal("Camera offline", vm.StatusMessage);
        Assert.True(vm.ShowOffline);
        Assert.False(vm.ShowCaptureButton);
        Assert.DoesNotContain("HTTP", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);

        vm.SetVisible(false);
        Assert.False(vm.IsStreaming);
        vm.Dispose();
    }

    [Fact]
    public async Task Disabled_camera_shows_offline_without_raw_errors()
    {
        var api = new DisabledCameraApi();
        var vm = Create(api);
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState is VideoViewportState.Unavailable or VideoViewportState.Offline);
        Assert.Equal("Camera offline", vm.StatusMessage);
        Assert.False(vm.CanCapture);
        vm.Dispose();
    }

    [Fact]
    public async Task Server_config_failure_says_server_unavailable()
    {
        var vm = Create(new FailingCameraApi());
        vm.SetVisible(true);
        await WaitUntil(() => vm.StatusMessage == "Server unavailable");
        Assert.True(vm.ShowOffline);
        Assert.DoesNotContain("refused", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        vm.Dispose();
    }

    [Fact]
    public async Task Leaving_the_tab_stops_the_stream()
    {
        var vm = Create(new MockHydroponicsApi());
        vm.SetVisible(true);
        await WaitUntil(() => vm.ViewportState == VideoViewportState.Live && vm.HasFrame);
        vm.SetVisible(false);
        Assert.False(vm.IsStreaming);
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

    private static VideoViewModel Create(
        Hydroponics.Core.Api.IHydroponicsApi api,
        TopBarViewModel? chrome = null,
        ICameraStreamClient? stream = null) =>
        new(
            chrome ?? new TopBarViewModel(),
            api,
            stream ?? new MockCameraStreamClient(),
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

    private sealed class DisabledCameraApi : MockHydroponicsApi
    {
        public override Task<CameraConfigDto> GetCameraConfigAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new CameraConfigDto { Enabled = false, ProxyStreamUrl = "/api/camera/stream" });
    }

    private sealed class FailingCameraApi : MockHydroponicsApi
    {
        public override Task<CameraConfigDto> GetCameraConfigAsync(CancellationToken cancellationToken) =>
            Task.FromException<CameraConfigDto>(new HttpRequestException("connection refused body"));
    }

    private sealed class FailingSnapshotApi : MockHydroponicsApi
    {
        public override Task<CameraStillDto> CaptureCameraSnapshotAsync(CancellationToken cancellationToken) =>
            Task.FromException<CameraStillDto>(new HttpRequestException("snapshot failed body"));
    }
}
