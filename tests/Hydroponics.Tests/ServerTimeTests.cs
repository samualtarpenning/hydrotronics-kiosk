using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.ApiClient.SignalR;
using Hydroponics.App.Navigation;
using Hydroponics.App.Preferences;
using Hydroponics.App.Screens;
using Hydroponics.App.Threading;
using Hydroponics.App.ViewModels;
using Hydroponics.App.Views;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Hydroponics.Tests;

public class ServerTimeTests
{
    [Fact]
    public void Server_clock_ticks_from_the_synced_utc_and_ignores_the_pi_clock()
    {
        var clock = new ServerClock();
        Assert.False(clock.IsSynced);
        Assert.Equal(DisplayTime.DefaultTimeZoneId, clock.TimeZoneId);

        var anchor = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        clock.Sync(Sample(anchor, "America/Chicago", -21600));
        var first = clock.UtcNow;
        Thread.Sleep(40);
        var second = clock.UtcNow;

        Assert.True(clock.IsSynced);
        Assert.True(second > first);
        Assert.InRange((second - first).TotalMilliseconds, 20, 2000);
        Assert.InRange((first - anchor).TotalSeconds, -1, 2);
        Assert.Equal(2020, second.Year);
        Assert.NotEqual(DateTimeOffset.UtcNow.Year, second.Year);
    }

    [Fact]
    public void Display_uses_the_iana_zone_and_falls_back_to_the_api_offset()
    {
        var clock = new ServerClock();
        clock.Sync(Sample(new DateTimeOffset(2026, 12, 18, 18, 30, 0, TimeSpan.Zero), "America/Chicago", -21600));

        var winter = clock.ToDisplay(new DateTimeOffset(2026, 12, 18, 18, 30, 0, TimeSpan.Zero));
        Assert.Equal(12, winter.Hour);
        Assert.Equal(30, winter.Minute);
        Assert.Equal(TimeSpan.FromHours(-6), winter.Offset);

        var summer = clock.ToDisplay(new DateTime(2026, 7, 18, 18, 0, 0, DateTimeKind.Utc));
        Assert.Equal(13, summer.Hour);
        Assert.Equal(TimeSpan.FromHours(-5), summer.Offset);

        clock.Sync(Sample(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), "Not/ARealZone", -18000, ntp: false, source: "manual"));
        var fallback = clock.ToDisplay(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromHours(-5), fallback.Offset);
        Assert.Equal(7, fallback.Hour);
    }

    [Fact]
    public void GeneratedAt_syncs_when_the_dashboard_has_no_time_object()
    {
        var clock = new ServerClock();
        clock.Sync(Sample(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero), "America/New_York", -18000));
        var generated = new DateTimeOffset(2024, 6, 1, 15, 0, 0, TimeSpan.Zero);
        clock.Sync(new DashboardResponse { GeneratedAt = generated });

        Assert.True(clock.IsSynced);
        Assert.Equal("America/New_York", clock.TimeZoneId);
        Assert.True(clock.NtpEnabled);
        Assert.InRange((clock.UtcNow - generated).TotalSeconds, -1, 2);
        Assert.Equal(11, clock.ToDisplay(generated).Hour);
        Assert.Equal(TimeSpan.FromHours(-4), clock.ToDisplay(generated).Offset);

        var fresh = new ServerClock();
        fresh.Sync(new DashboardResponse { GeneratedAt = generated });
        Assert.Equal(DisplayTime.DefaultTimeZoneId, fresh.TimeZoneId);
        Assert.InRange((fresh.UtcNow - generated).TotalSeconds, -1, 2);

        fresh.Sync(new SystemStatusDto());
        Assert.InRange((fresh.UtcNow - generated).TotalSeconds, -1, 2);
    }

    [Fact]
    public void Air_quality_today_range_comes_from_the_api_summary()
    {
        var metric = new DashboardMetricDto
        {
            Metric = AirQualityReading.MetricName,
            Installed = true,
            Value = 402,
            Unit = "counts",
            Usual = 400,
            Quality = "valid"
        };
        var samples = new List<AirSample>
        {
            new(DateTimeOffset.UtcNow.AddDays(-2), 100),
            new(DateTimeOffset.UtcNow, 500)
        };

        var missing = AirQualityReading.Assess(metric, samples, DateTimeOffset.UtcNow);
        Assert.Null(missing.TodayLowPercent);
        Assert.Null(missing.TodayHighPercent);

        var fromApi = AirQualityReading.Assess(metric, samples, DateTimeOffset.UtcNow, todayMin: 380, todayMax: 420);
        Assert.Equal(-5, fromApi.TodayLowPercent!.Value, 3);
        Assert.Equal(5, fromApi.TodayHighPercent!.Value, 3);
    }

    [Fact]
    public void Screen_timestamps_use_the_server_zone()
    {
        var clock = new ServerClock();
        var instant = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);
        clock.Sync(Sample(instant, "America/New_York", -18000));
        var chrome = new TopBarViewModel();
        var alarms = new AlarmsViewModel(chrome);
        var controls = new ControlsViewModel(chrome);
        ScreenMapper.ApplyDashboard(new DashboardResponse
        {
            GeneratedAt = instant,
            Time = Sample(instant, "America/New_York", -18000),
            ActiveAlerts =
            [
                new AlertDto
                {
                    Id = 9,
                    Severity = "warning",
                    Category = "crop",
                    Title = "Warm",
                    Message = "Warm",
                    CreatedAt = instant,
                    Active = true
                }
            ],
            Actuators =
            [
                new ActuatorDto
                {
                    Kind = "pump",
                    Id = Guid.NewGuid(),
                    Mode = "manual",
                    On = true,
                    Override = new ActuatorOverrideDto
                    {
                        On = true,
                        EndsAt = new DateTimeOffset(2026, 12, 18, 23, 0, 0, TimeSpan.Zero)
                    }
                }
            ]
        }, new HomeViewModel(), controls, alarms, chrome, new SystemViewModel(), new ProfileEditorViewModel(), clock: clock);

        Assert.Equal("1:00 PM", alarms.Visible[0].TimeText);
        Assert.Equal("6:00 PM", controls.Pumps.ReturnAtText);

        var calibration = new CalibrationViewModel(chrome);
        ScreenMapper.ApplyCalibrations(
        [
            new CalibrationRecordDto
            {
                Metric = "ph",
                DueState = "dueSoon",
                PerformedUtc = new DateTimeOffset(2026, 11, 20, 18, 0, 0, TimeSpan.Zero),
                NextDueUtc = instant.AddDays(3)
            }
        ], calibration, clock);
        Assert.Equal("Calibrated Nov 20", calibration.Probes[0].CalibratedText);
        Assert.Equal("Due in 3 days", calibration.Probes[0].DueText);
    }

    [Fact]
    public void Shell_clock_uses_12_hour_text_from_the_server()
    {
        var clock = new ServerClock();
        clock.Sync(Sample(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero), "America/Chicago", -21600));
        var shell = new ShellViewModel(
            new NavigationService(
                new HomeViewModel(),
                new TrendsViewModel(new TopBarViewModel()),
                new ControlsViewModel(new TopBarViewModel()),
                TestVideo.Create(new TopBarViewModel()),
                new AlarmsViewModel(new TopBarViewModel()),
                new SystemViewModel(),
                new ProfileEditorViewModel(),
                new CalibrationViewModel(new TopBarViewModel()),
                new CalibrationWizardViewModel(),
                new TopBarViewModel()),
            new MockLiveConnection(new MockHydroponicsApi()),
            new FixedUnits(),
            new InlineUiThread(),
            new HomeViewModel(),
            new SystemViewModel(clock),
            new ProfileEditorViewModel(),
            new TopBarViewModel(),
            clock);
        shell.RefreshClock();
        Assert.EndsWith("PM", shell.ClockText, StringComparison.Ordinal);
        Assert.StartsWith("12:", shell.ClockText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mock_applies_ntp_manual_and_zone_edits()
    {
        var api = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero)));
        var initial = await api.GetSystemTimeAsync(CancellationToken.None);
        Assert.Equal("ntp", initial.TimeSource);
        Assert.True(initial.NtpEnabled);
        Assert.True(initial.NtpSynced);
        Assert.Equal("America/Chicago", initial.TimeZoneId);

        var manual = await api.UpdateSystemTimeAsync(new UpdateSystemTimeRequest
        {
            UseNtp = false,
            TimeZoneId = "America/Denver",
            UtcTime = "2026-12-18T18:00:00.000Z"
        }, CancellationToken.None);
        Assert.Equal("manual", manual.TimeSource);
        Assert.False(manual.NtpEnabled);
        Assert.False(manual.NtpSynced);
        Assert.Equal("America/Denver", manual.TimeZoneId);
        Assert.Equal(-7 * 3600, manual.UtcOffsetSeconds);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero), manual.ServerUtc);

        var dash = await api.GetDashboardAsync(CancellationToken.None);
        Assert.Equal("manual", dash.Time!.TimeSource);
        var status = await api.GetSystemStatusAsync(CancellationToken.None);
        Assert.Equal("America/Denver", status.Time!.TimeZoneId);
        Assert.False(status.ClockSynced);

        var zoneOnly = await Assert.ThrowsAsync<HydroponicsApiException>(() => api.UpdateSystemTimeAsync(
            new UpdateSystemTimeRequest { TimeZoneId = "Nope/Zone", UseNtp = false, UtcTime = "2026-12-18T18:00:00Z" },
            CancellationToken.None));
        Assert.Equal(400, zoneOnly.StatusCode);
        Assert.Equal("America/Denver", (await api.GetSystemTimeAsync(CancellationToken.None)).TimeZoneId);

        var missing = await Assert.ThrowsAsync<HydroponicsApiException>(() => api.UpdateSystemTimeAsync(
            new UpdateSystemTimeRequest { UseNtp = false },
            CancellationToken.None));
        Assert.Equal(400, missing.StatusCode);

        var ancient = await Assert.ThrowsAsync<HydroponicsApiException>(() => api.UpdateSystemTimeAsync(
            new UpdateSystemTimeRequest { UseNtp = false, UtcTime = "1999-01-01T00:00:00Z" },
            CancellationToken.None));
        Assert.Equal(400, ancient.StatusCode);

        var restored = await api.UpdateSystemTimeAsync(new UpdateSystemTimeRequest { UseNtp = true, TimeZoneId = "UTC" }, CancellationToken.None);
        Assert.Equal("ntp", restored.TimeSource);
        Assert.True(restored.NtpSynced);
        Assert.Equal("UTC", restored.TimeZoneId);
        Assert.Equal(0, restored.UtcOffsetSeconds);
    }

    [Fact]
    public async Task Http_client_puts_system_time_and_surfaces_400()
    {
        string? method = null;
        string? path = null;
        string? body = null;
        var api = Client(request =>
        {
            method = request.Method.Method;
            path = request.RequestUri!.AbsolutePath;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Json("""
                {"serverUtc":"2026-12-18T18:00:00.000Z","timeZoneId":"America/Phoenix","utcOffsetSeconds":-25200,"ntpEnabled":false,"ntpSynced":false,"timeSource":"manual"}
                """);
        });

        var updated = await api.UpdateSystemTimeAsync(new UpdateSystemTimeRequest
        {
            UseNtp = false,
            TimeZoneId = "America/Phoenix",
            UtcTime = "2026-12-18T18:00:00.000Z"
        }, CancellationToken.None);

        Assert.Equal("PUT", method);
        Assert.Equal("/api/system/time", path);
        Assert.Contains("\"useNtp\":false", body, StringComparison.Ordinal);
        Assert.Contains("\"timeZoneId\":\"America/Phoenix\"", body, StringComparison.Ordinal);
        Assert.Contains("\"utcTime\":\"2026-12-18T18:00:00.000Z\"", body, StringComparison.Ordinal);
        Assert.Equal("manual", updated.TimeSource);
        Assert.Equal(-25200, updated.UtcOffsetSeconds);

        var read = Client(_ => Json("""
            {"serverUtc":"2026-12-18T16:55:00.123Z","timeZoneId":"America/Chicago","utcOffsetSeconds":-21600,"ntpEnabled":true,"ntpSynced":true,"timeSource":"ntp"}
            """));
        var current = await read.GetSystemTimeAsync(CancellationToken.None);
        Assert.Equal("America/Chicago", current.TimeZoneId);
        Assert.Equal("ntp", current.TimeSource);
        Assert.True(current.NtpSynced);

        var rejected = Client(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("bad zone", Encoding.UTF8, "text/plain")
        });
        var error = await Assert.ThrowsAsync<HydroponicsApiException>(() => rejected.UpdateSystemTimeAsync(
            new UpdateSystemTimeRequest { TimeZoneId = "Nope/Zone" },
            CancellationToken.None));
        Assert.Equal(400, error.StatusCode);
    }

    [Fact]
    public void SignalR_time_updated_is_delivered_to_subscribers()
    {
        var connection = new SignalRLiveConnection(
            Options.Create(new HydroponicsClientOptions { BaseUrl = "http://127.0.0.1:9", HubPath = "/hubs/live" }),
            NullLogger<SignalRLiveConnection>.Instance);
        SystemTimeDto? seen = null;
        connection.TimeUpdated += (_, time) => seen = time;
        var dto = Sample(DateTimeOffset.Parse("2026-12-18T16:55:00.123Z"), "America/Chicago", -21600);
        connection.RaiseTimeUpdated(dto);
        Assert.Same(dto, seen);
    }

    [Fact]
    public async Task Live_time_and_dashboard_sync_the_screen_clock()
    {
        var apiClock = new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero));
        var api = new MockHydroponicsApi(apiClock);
        var live = new MockLiveConnection(api);
        var clock = new ServerClock();
        var chrome = new TopBarViewModel();
        var system = new SystemViewModel(clock, api);
        var session = new ScreenSession(
            api,
            live,
            new NavigationService(
                new HomeViewModel(),
                new TrendsViewModel(chrome),
                new ControlsViewModel(chrome),
                TestVideo.Create(chrome),
                new AlarmsViewModel(chrome),
                system,
                new ProfileEditorViewModel(),
                new CalibrationViewModel(chrome),
                new CalibrationWizardViewModel(),
                chrome),
            new InlineUiThread(),
            new HomeViewModel(),
            new TrendsViewModel(chrome),
            new ControlsViewModel(chrome),
            new AlarmsViewModel(chrome),
            system,
            new ProfileEditorViewModel(),
            chrome,
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            new ScreenRefreshOptions(),
            clock: clock);

        var eastern = Sample(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero), "America/New_York", -18000);
        live.PublishTime(eastern);
        Assert.Equal("America/New_York", clock.TimeZoneId);
        Assert.Equal(13, clock.DisplayNow.Hour);

        await session.LoadAsync();
        Assert.Equal("America/Chicago", clock.TimeZoneId);
        Assert.Equal("ntp", clock.TimeSource);
        Assert.Equal(clock.DisplayNow.ToString("h:mm tt", CultureInfo.InvariantCulture), system.SystemTimeSummary);
        await session.DisposeAsync();
    }

    [Fact]
    public void System_time_json_is_camel_case()
    {
        var json = JsonSerializer.Serialize(Sample(DateTimeOffset.Parse("2026-12-18T16:55:00.123Z"), "America/Chicago", -21600), HydroponicsJsonContext.Default.SystemTimeDto);
        Assert.Contains("\"serverUtc\":", json, StringComparison.Ordinal);
        Assert.Contains("\"timeZoneId\":\"America/Chicago\"", json, StringComparison.Ordinal);
        Assert.Contains("\"utcOffsetSeconds\":-21600", json, StringComparison.Ordinal);
        Assert.Contains("\"timeSource\":\"ntp\"", json, StringComparison.Ordinal);
        var request = JsonSerializer.Serialize(new UpdateSystemTimeRequest { UseNtp = true, TimeZoneId = "UTC" }, HydroponicsJsonContext.Default.UpdateSystemTimeRequest);
        Assert.Contains("\"useNtp\":true", request, StringComparison.Ordinal);
        Assert.DoesNotContain("utcTime", request, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task System_time_editor_shows_the_api_clock_and_applies_or_reports_failure()
    {
        var apiClock = new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero));
        var api = new MockHydroponicsApi(apiClock);
        var clock = new ServerClock();
        clock.Sync(await api.GetSystemTimeAsync(CancellationToken.None));
        var vm = new SystemViewModel(clock, api);
        var status = await api.GetSystemStatusAsync(CancellationToken.None);
        vm.Apply(status, SystemLinkState.Live, clock.UtcNow.UtcDateTime, clock.UtcNow.UtcDateTime);

        var view = new SystemView { DataContext = vm, Width = 800, Height = 480 };
        var window = new Window
        {
            Content = view,
            Width = 800,
            Height = 480,
            SystemDecorations = SystemDecorations.None
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var editor = view.FindControl<Border>("TimeEditor");
        Assert.NotNull(editor);
        Assert.False(editor!.IsVisible);
        var networkTile = Assert.Single(vm.SystemTiles, tile => tile.Title == "NETWORK / SERVER:");
        var systemTimeRow = Assert.Single(networkTile.Rows, item => item.Label == "System time");
        Assert.Equal(vm.SystemTimeSummary, systemTimeRow.Value);
        Assert.Equal("12:00 PM", vm.SystemTimeSummary);
        Assert.Contains(vm.DetailRows, item => item.Label == "Clock (NTP)" && item.Value == "Synced");

        vm.OpenTimeEditorCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsVisible);
        Assert.Contains("Central Time", vm.EditorZoneText, StringComparison.Ordinal);
        Assert.Equal("NTP synced", vm.NtpBadgeText);
        Assert.Equal("12:00 PM", vm.EditorTimeText);

        var steppers = view.FindControl<UniformGrid>("StepperRow");
        Assert.NotNull(steppers);
        Assert.False(steppers!.IsVisible);

        vm.UseNtp = false;
        Dispatcher.UIThread.RunJobs();
        Assert.True(steppers.IsVisible);
        Assert.Equal("Manual", vm.NtpBadgeText);

        var monthDown = view.FindControl<Button>("MonthDownButton");
        var apply = view.FindControl<Button>("ApplyTimeButton");
        var cancel = view.FindControl<Button>("CancelTimeButton");
        Assert.NotNull(monthDown);
        Assert.NotNull(apply);
        Assert.NotNull(cancel);
        Assert.True(monthDown!.MinWidth >= 44 && monthDown.MinHeight >= 44);
        Assert.True(apply!.MinHeight >= 56);
        Assert.True(cancel!.MinHeight >= 56);

        vm.NextZoneCommand.Execute(null);
        Assert.Equal("America/New_York", vm.SelectedZoneId);
        vm.PreviousZoneCommand.Execute(null);
        Assert.Equal("America/Chicago", vm.SelectedZoneId);

        var hour = vm.HourText;
        vm.HourUpCommand.Execute(null);
        Assert.NotEqual(hour, vm.HourText);

        await vm.ApplyTimeCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.IsTimeEditorOpen);
        Assert.Equal("", vm.TimeError);
        var updated = await api.GetSystemTimeAsync(CancellationToken.None);
        Assert.False(updated.NtpEnabled);
        Assert.Equal("manual", updated.TimeSource);
        Assert.Equal("manual", clock.TimeSource);
        Assert.Equal(clock.DisplayNow.ToString("h:mm tt", CultureInfo.InvariantCulture), vm.SystemTimeSummary);

        var rejected = Client(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("no", Encoding.UTF8, "text/plain")
        });
        var failing = new SystemViewModel(clock, rejected);
        failing.OpenTimeEditorCommand.Execute(null);
        failing.UseNtp = false;
        await failing.ApplyTimeCommand.ExecuteAsync(null);
        Assert.True(failing.IsTimeEditorOpen);
        Assert.Contains("Couldn't set that time", failing.TimeError, StringComparison.Ordinal);

        var offline = new SystemViewModel(clock, null);
        offline.OpenTimeEditorCommand.Execute(null);
        await offline.ApplyTimeCommand.ExecuteAsync(null);
        Assert.True(offline.IsTimeEditorOpen);
        Assert.Contains("Offline", offline.TimeError, StringComparison.Ordinal);

        window.Close();
    }

    private static SystemTimeDto Sample(DateTimeOffset utc, string zone, int offset, bool ntp = true, string source = "ntp") => new()
    {
        ServerUtc = utc,
        TimeZoneId = zone,
        UtcOffsetSeconds = offset,
        NtpEnabled = ntp,
        NtpSynced = ntp,
        TimeSource = source
    };

    private static HttpHydroponicsApi Client(Func<HttpRequestMessage, HttpResponseMessage> send)
    {
        var http = new HttpClient(new StubHandler(send)) { BaseAddress = new Uri("http://127.0.0.1:5080/") };
        return new HttpHydroponicsApi(http);
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class FixedUnits : IUnitPreferences
    {
        public TemperatureUnit TemperatureUnit => TemperatureUnit.Fahrenheit;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _send;
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_send(request));
    }
}
