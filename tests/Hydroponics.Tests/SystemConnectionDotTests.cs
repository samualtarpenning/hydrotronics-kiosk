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

public class SystemConnectionDotTests
{
    [Fact]
    public void Status_apply_does_not_turn_the_dot_green_without_signalr()
    {
        var now = new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);
        var system = new SystemViewModel();
        var status = DesignDashboard.SystemOk(now);

        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalOffline);
        Assert.False(system.IsSignalBusy);

        system.ApplyLiveConnection(LiveConnectionState.Connected);
        Assert.True(system.IsSignalConnected);
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.True(system.IsSignalConnected);
        Assert.False(system.IsSignalOffline);

        system.ApplyLiveConnection(LiveConnectionState.Reconnecting);
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);

        system.ApplyLiveConnection(LiveConnectionState.Connecting);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);

        system.ApplyLiveConnection(LiveConnectionState.Disconnected);
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalOffline);
    }

    [Fact]
    public async Task System_dot_follows_signalr_and_survives_dashboard_reloads()
    {
        var api = new CountingDashboardApi(new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero))));
        var live = new FakeLiveConnection();
        var chrome = new TopBarViewModel();
        var system = new SystemViewModel();
        var navigation = new NavigationService(
            new HomeViewModel(),
            new TrendsViewModel(chrome),
            new ControlsViewModel(chrome),
            TestVideo.Create(chrome),
            new AlarmsViewModel(chrome),
            system,
            new ProfileEditorViewModel(),
            new CalibrationViewModel(chrome),
            new CalibrationWizardViewModel(),
            chrome);
        await using var session = new ScreenSession(
            api,
            live,
            navigation,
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
            new ScreenRefreshOptions());

        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalOffline);

        live.SimulateState(LiveConnectionState.Connecting);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);

        live.SimulateState(LiveConnectionState.Connected);
        Assert.True(system.IsSignalConnected);
        Assert.False(system.IsSignalBusy);
        Assert.False(system.IsSignalOffline);

        live.SimulateState(LiveConnectionState.Reconnecting);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);

        var beforeLoad = api.DashboardCalls;
        await session.LoadAsync();
        Assert.True(api.DashboardCalls > beforeLoad);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);

        var beforeReload = api.DashboardCalls;
        live.PublishReadings();
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (api.DashboardCalls <= beforeReload && DateTime.UtcNow < deadline)
            await Task.Delay(20);
        Assert.True(api.DashboardCalls > beforeReload);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalBusy);
        Assert.False(system.IsSignalOffline);

        live.SimulateState(LiveConnectionState.Disconnected);
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalOffline);

        await session.LoadAsync();
        Assert.False(system.IsSignalConnected);
        Assert.True(system.IsSignalOffline);
        Assert.False(system.IsSignalBusy);
    }

    private sealed class FakeLiveConnection : ILiveConnection
    {
        public LiveConnectionState State { get; private set; } = LiveConnectionState.Disconnected;
        public event EventHandler<LiveConnectionState>? StateChanged;
        public event EventHandler<CurrentReadings>? ReadingsReceived;
#pragma warning disable CS0067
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

        public void SimulateState(LiveConnectionState state)
        {
            if (State == state)
                return;
            State = state;
            StateChanged?.Invoke(this, state);
        }

        public void PublishReadings() =>
            ReadingsReceived?.Invoke(this, new CurrentReadings { Timestamp = DateTimeOffset.UtcNow });
    }

    private sealed class CountingDashboardApi : IHydroponicsApi
    {
        private readonly MockHydroponicsApi _inner;
        public CountingDashboardApi(MockHydroponicsApi inner) => _inner = inner;
        public int DashboardCalls { get; private set; }

        public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken)
        {
            DashboardCalls++;
            return _inner.GetDashboardAsync(cancellationToken);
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
        public Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken) => _inner.GetSystemStatusAsync(cancellationToken);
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
}
