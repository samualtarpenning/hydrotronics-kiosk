using System.Text.Json;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.Threading;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

public class ServerVersionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("v4.0.0", "v4.0.0")]
    [InlineData("4.0.0+deadbeef", "v4.0.0")]
    [InlineData("v4.0.1-rc.1+sha", "v4.0.1-rc.1")]
    [InlineData("  4.0.0+abc1234  ", "v4.0.0")]
    public void Formatter_strips_build_metadata_and_keeps_one_leading_v(string raw, string expected)
    {
        Assert.Equal(expected, SystemFormat.ServerVersion(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+sha")]
    [InlineData("v")]
    public void Formatter_uses_the_empty_fallback(string? raw)
    {
        Assert.Equal(SystemFormat.None, SystemFormat.ServerVersion(raw));
    }

    [Fact]
    public void Dashboard_server_version_populates_the_header_and_details()
    {
        const string json = """
            {"generatedAt":"2026-12-18T18:00:00Z","serverVersion":"4.0.0+deadbeef"}
            """;
        var dash = JsonSerializer.Deserialize(json, HydroponicsJsonContext.Default.DashboardResponse);
        Assert.NotNull(dash);
        Assert.Equal("4.0.0+deadbeef", dash.ServerVersion);

        var now = Now;
        var system = new SystemViewModel();
        var seeded = DesignDashboard.SystemOk(now);
        seeded.ServerVersion = "v3.9.0";
        system.Apply(seeded, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.Equal("Server v3.9.0", VersionRow(system));

        Apply(dash, system);
        Assert.Equal("v4.0.0", system.ServerVersionText);
        Assert.Equal("v4.0.0", system.HostLine);
        Assert.Equal("Server v4.0.0", VersionRow(system));

        dash.ServerVersion = "   ";
        Apply(dash, system);
        Assert.Equal("v4.0.0", system.ServerVersionText);
        Assert.Equal("v4.0.0", system.HostLine);
        Assert.Equal("Server v4.0.0", VersionRow(system));
    }

    [Fact]
    public async Task Mock_fixtures_publish_v4_0_0()
    {
        var api = new MockHydroponicsApi(new ManualClock(Now));
        var dash = await api.GetDashboardAsync(CancellationToken.None);
        var status = await api.GetSystemStatusAsync(CancellationToken.None);

        Assert.Equal("v4.0.0", dash.ServerVersion);
        Assert.Equal("v4.0.0", status.ServerVersion);
        Assert.Equal("v4.0.0", DesignDashboard.Startup(Now).ServerVersion);
        Assert.Equal("v4.0.0", DesignDashboard.Held(Now).ServerVersion);
    }

    [Fact]
    public async Task Startup_dashboard_version_updates_when_system_status_arrives()
    {
        var system = new SystemViewModel();
        var ui = new VersionProbeUi(() => system.ServerVersionText);
        var live = new FakeLiveConnection();
        var chrome = new TopBarViewModel();
        var home = new HomeViewModel();
        var trends = new TrendsViewModel(chrome);
        var navigation = new NavigationService(
            home,
            trends,
            new ControlsViewModel(chrome),
            new AlarmsViewModel(chrome),
            system,
            new ProfileEditorViewModel(),
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            chrome);
        await using var session = new ScreenSession(
            new VersionApi(new MockHydroponicsApi(new ManualClock(Now))),
            live,
            navigation,
            ui,
            home,
            trends,
            new ControlsViewModel(chrome),
            new AlarmsViewModel(chrome),
            system,
            new ProfileEditorViewModel(),
            chrome,
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            new ScreenRefreshOptions());

        Assert.Equal(SystemFormat.None, system.ServerVersionText);
        Assert.Equal("", system.HostLine);

        await session.LoadAsync();

        Assert.Equal(NavigationKeys.Home, navigation.CurrentKey);
        Assert.Equal("v4.0.0", system.ServerVersionText);
        Assert.Equal("v4.0.0", system.HostLine);
        Assert.Equal("Server v4.0.0", VersionRow(system));

        navigation.Navigate(NavigationKeys.Trends);
        ui.Watch = true;
        live.PublishStatus(Status("v4.1.0+abc123"));

        Assert.True(ui.ChangedOnUiThread);
        Assert.Equal("v4.1.0", system.ServerVersionText);
        Assert.Equal("v4.1.0", system.HostLine);
        Assert.Equal("Server v4.1.0", VersionRow(system));

        navigation.Navigate(NavigationKeys.System);
        Assert.Same(system, navigation.CurrentPage);
        Assert.Equal("v4.1.0", system.ServerVersionText);
        Assert.Equal("Server v4.1.0", VersionRow(system));

        ui.ChangedOnUiThread = false;
        live.PublishStatus(Status("v4.2.0+def456"));
        Assert.True(ui.ChangedOnUiThread);
        Assert.Equal("v4.2.0", system.ServerVersionText);
        Assert.Equal("v4.2.0", system.HostLine);
        Assert.Equal("Server v4.2.0", VersionRow(system));
    }

    private static SystemStatusDto Status(string version)
    {
        var status = DesignDashboard.SystemOk(Now);
        status.ServerVersion = version;
        status.Time = new SystemTimeDto
        {
            ServerUtc = Now,
            TimeZoneId = "America/Chicago",
            UtcOffsetSeconds = -21600,
            NtpEnabled = true,
            NtpSynced = true,
            TimeSource = "ntp"
        };
        return status;
    }

    private static string VersionRow(SystemViewModel system) =>
        system.DetailRows.Single(row => row.Label == "Versions").Value;

    private static void Apply(DashboardResponse dash, SystemViewModel system)
    {
        var chrome = new TopBarViewModel();
        ScreenMapper.ApplyDashboard(
            dash,
            new HomeViewModel(),
            new ControlsViewModel(chrome),
            new AlarmsViewModel(chrome),
            chrome,
            system,
            new ProfileEditorViewModel());
    }

    private sealed class VersionProbeUi : IUiThread
    {
        private readonly Func<string> _version;

        public VersionProbeUi(Func<string> version) => _version = version;

        public bool Watch { get; set; }

        public bool ChangedOnUiThread { get; set; }

        public void Post(Action action)
        {
            var before = _version();
            action();
            if (Watch && _version() != before)
                ChangedOnUiThread = true;
        }
    }

    /// <summary>
    /// Dashboard carries <c>4.0.0+deadbeef</c>. HTTP system status omits <c>serverVersion</c>
    /// so the first paint has to come from the dashboard, before any <c>SystemStatusUpdated</c>.
    /// </summary>
    private sealed class VersionApi : IHydroponicsApi
    {
        private readonly MockHydroponicsApi _inner;

        public VersionApi(MockHydroponicsApi inner) => _inner = inner;

        public async Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken)
        {
            var dash = await _inner.GetDashboardAsync(cancellationToken);
            dash.ServerVersion = "4.0.0+deadbeef";
            return dash;
        }

        public async Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken)
        {
            var status = await _inner.GetSystemStatusAsync(cancellationToken);
            status.ServerVersion = null;
            return status;
        }

        public Task<IReadOnlyList<MetricInventoryDto>> GetMetricsAsync(CancellationToken cancellationToken) => _inner.GetMetricsAsync(cancellationToken);
        public Task<ProfileDocument> GetProfileAsync(CancellationToken cancellationToken) => _inner.GetProfileAsync(cancellationToken);
        public Task<ProfileDocument> SaveProfileSetpointsAsync(SetpointWriteRequest request, CancellationToken cancellationToken) => _inner.SaveProfileSetpointsAsync(request, cancellationToken);
        public Task<ProfileDocument> RestoreProfileDefaultsAsync(CancellationToken cancellationToken) => _inner.RestoreProfileDefaultsAsync(cancellationToken);
        public Task<CalibrationWizardDto> GetCalibrationWizardAsync(CancellationToken cancellationToken) => _inner.GetCalibrationWizardAsync(cancellationToken);
        public Task<CalibrationSessionDto?> GetCalibrationSessionAsync(CancellationToken cancellationToken) => _inner.GetCalibrationSessionAsync(cancellationToken);
        public Task<CalibrationSessionDto> StartCalibrationSessionAsync(CalibrationSessionStartRequest request, CancellationToken cancellationToken) => _inner.StartCalibrationSessionAsync(request, cancellationToken);
        public Task<CalibrationSessionDto> AdvanceCalibrationSessionAsync(CancellationToken cancellationToken) => _inner.AdvanceCalibrationSessionAsync(cancellationToken);
        public Task<CalibrationSessionDto> SkipCalibrationSessionAsync(CancellationToken cancellationToken) => _inner.SkipCalibrationSessionAsync(cancellationToken);
        public Task<CalibrationSessionDto> CancelCalibrationSessionAsync(CancellationToken cancellationToken) => _inner.CancelCalibrationSessionAsync(cancellationToken);
        public Task<CalibrationSessionDto> FinishCalibrationSessionAsync(CancellationToken cancellationToken) => _inner.FinishCalibrationSessionAsync(cancellationToken);
        public Task<DosingStatusDto> GetDosingAsync(CancellationToken cancellationToken) => _inner.GetDosingAsync(cancellationToken);
        public Task<IReadOnlyList<CalibrationRecordDto>> GetCalibrationsAsync(CancellationToken cancellationToken) => _inner.GetCalibrationsAsync(cancellationToken);
        public Task SetOverrideAsync(Guid actuatorId, OverrideRequest request, CancellationToken cancellationToken) => _inner.SetOverrideAsync(actuatorId, request, cancellationToken);
        public Task ClearOverrideAsync(Guid actuatorId, CancellationToken cancellationToken) => _inner.ClearOverrideAsync(actuatorId, cancellationToken);
        public Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken) => _inner.AcknowledgeDashboardAlertAsync(id, cancellationToken);
        public Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken) => _inner.AcknowledgeAllDashboardAlertsAsync(cancellationToken);
        public Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken) => _inner.GetAlertHistoryAsync(cancellationToken);
        public Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken) => _inner.GetHistoryRangeAsync(metric, range, cancellationToken);
        public Task<CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken) => _inner.GetCurrentReadingsAsync(cancellationToken);
        public Task<MetricHistory> GetHistoryAsync(MetricId metric, DateTimeOffset from, DateTimeOffset to, string bucket, CancellationToken cancellationToken) => _inner.GetHistoryAsync(metric, from, to, bucket, cancellationToken);
        public Task<MetricHistory> GetHourlyHistoryAsync(MetricId metric, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => _inner.GetHourlyHistoryAsync(metric, from, to, cancellationToken);
        public Task<IReadOnlyList<ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken) => _inner.GetActuatorsAsync(cancellationToken);
        public Task<ActuatorState> SetPowerAsync(ActuatorId id, bool on, CancellationToken cancellationToken) => _inner.SetPowerAsync(id, on, cancellationToken);
        public Task<ActuatorState> SetManualOverrideAsync(ActuatorId id, bool on, TimeSpan expiresIn, CancellationToken cancellationToken) => _inner.SetManualOverrideAsync(id, on, expiresIn, cancellationToken);
        public Task<ActuatorState> StartTimedRunAsync(ActuatorId id, TimeSpan duration, CancellationToken cancellationToken) => _inner.StartTimedRunAsync(id, duration, cancellationToken);
        public Task<ActuatorState> SetRecurringCycleAsync(ActuatorId id, TimeSpan onDuration, TimeSpan offDuration, CancellationToken cancellationToken) => _inner.SetRecurringCycleAsync(id, onDuration, offDuration, cancellationToken);
        public Task<ActuatorState> CancelTimerAsync(ActuatorId id, CancellationToken cancellationToken) => _inner.CancelTimerAsync(id, cancellationToken);
        public Task<ActuatorState> ExtendTimerAsync(ActuatorId id, TimeSpan additional, CancellationToken cancellationToken) => _inner.ExtendTimerAsync(id, additional, cancellationToken);
        public Task<IReadOnlyList<Schedule>> GetSchedulesAsync(CancellationToken cancellationToken) => _inner.GetSchedulesAsync(cancellationToken);
        public Task<Schedule> UpsertScheduleAsync(Schedule schedule, CancellationToken cancellationToken) => _inner.UpsertScheduleAsync(schedule, cancellationToken);
        public Task DeleteScheduleAsync(string id, CancellationToken cancellationToken) => _inner.DeleteScheduleAsync(id, cancellationToken);
        public Task<IReadOnlyList<Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken) => _inner.GetAlarmsAsync(includeCleared, cancellationToken);
        public Task<Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken) => _inner.AcknowledgeAlarmAsync(id, cancellationToken);
        public Task<GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken) => _inner.GetGrowProfilesAsync(cancellationToken);
        public Task<ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken) => _inner.GetActiveStageAsync(cancellationToken);
        public Task<ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken) => _inner.SetActiveStageAsync(stageId, cancellationToken);
        public Task<DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken) => _inner.GetDeviceHealthAsync(cancellationToken);
        public Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken) => _inner.GetSystemTimeAsync(cancellationToken);
        public Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken) => _inner.UpdateSystemTimeAsync(request, cancellationToken);
    }

    private sealed class FakeLiveConnection : ILiveConnection
    {
        public LiveConnectionState State { get; private set; } = LiveConnectionState.Disconnected;
#pragma warning disable CS0067
        public event EventHandler<LiveConnectionState>? StateChanged;
        public event EventHandler<CurrentReadings>? ReadingsReceived;
        public event EventHandler<ActuatorState>? ActuatorChanged;
        public event EventHandler<ActuatorDto>? ActuatorStateChanged;
        public event EventHandler<Alarm>? AlarmChanged;
        public event EventHandler<DeviceHealthReport>? HealthChanged;
        public event EventHandler<SystemStatusDto>? SystemStatusReceived;
        public event EventHandler? TimersUpdated;
        public event EventHandler<IReadOnlyList<LatchDto>>? LatchesUpdated;
        public event EventHandler<RestartRecordDto>? RestartRecorded;
        public event EventHandler<SystemTimeDto>? TimeUpdated;
#pragma warning restore CS0067

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void PublishStatus(SystemStatusDto status) => SystemStatusReceived?.Invoke(this, status);
    }
}
