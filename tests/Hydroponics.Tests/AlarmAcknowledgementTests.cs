using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Navigation;
using Hydroponics.App.Screens;
using Hydroponics.App.Threading;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

public class AlarmAcknowledgementTests
{
    [Fact]
    public async Task Acknowledging_an_alert_moves_it_to_history_and_updates_the_banner()
    {
        var api = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero)));
        await using var harness = await AlarmHarness.StartAsync(api);

        Assert.Equal(2, harness.Home.ActiveAlarmCount);
        Assert.Equal(2, harness.Alarms.ActiveCount);
        Assert.Equal(4, harness.Alarms.Visible.Count);
        Assert.Equal("Humidity high", harness.Home.BannerTitle);
        Assert.True(harness.Home.HasActiveAlarms);

        harness.Alarms.SelectCommand.Execute(harness.Alarms.Visible.Single(row => row.Id == "2"));
        await harness.Alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);

        var dash = await api.GetDashboardAsync(CancellationToken.None);
        var acknowledged = dash.ActiveAlerts.Single(alert => alert.Id == 2);
        Assert.True(acknowledged.Active);
        Assert.NotNull(acknowledged.AcknowledgedAt);

        Assert.DoesNotContain(harness.Alarms.Visible, row => row.Id == "2");
        Assert.Equal(1, harness.Alarms.ActiveCount);
        Assert.Equal(1, harness.Home.ActiveAlarmCount);
        Assert.Equal(1, harness.Chrome.AlarmCount);
        Assert.Contains(harness.Alarms.History, row => row.Id == "2" && row.AckText == "Yes");
        Assert.Equal("Humidity critical high", harness.Home.BannerTitle);
        Assert.True(harness.Home.HasActiveAlarms);
        Assert.True(harness.Home.ShowAlarmBanner);
    }

    [Fact]
    public async Task Acknowledge_all_uses_one_batch_call_and_clears_active_alarms()
    {
        var inner = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero)));
        var api = new CountingAcknowledgeApi(inner);
        await using var harness = await AlarmHarness.StartAsync(api);

        await harness.Alarms.AcknowledgeAllCommand.ExecuteAsync(null);

        Assert.Equal(1, api.AcknowledgeAllCalls);
        Assert.Equal(0, api.AcknowledgeOneCalls);
        Assert.Empty(harness.Alarms.Visible);
        Assert.Equal(0, harness.Alarms.ActiveCount);
        Assert.Equal(0, harness.Home.ActiveAlarmCount);
        Assert.False(harness.Home.HasActiveAlarms);
        Assert.False(harness.Home.ShowAlarmBanner);
        Assert.Equal("", harness.Home.BannerTitle);
        Assert.Equal(4, harness.Alarms.History.Count);
    }

    [Fact]
    public async Task Failed_acknowledge_keeps_the_alarm_and_shows_an_error()
    {
        var inner = new MockHydroponicsApi(new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero)));
        var api = new CountingAcknowledgeApi(inner) { FailAcknowledge = true };
        await using var harness = await AlarmHarness.StartAsync(api);

        harness.Alarms.SelectCommand.Execute(harness.Alarms.Visible.Single(row => row.Id == "2"));
        await harness.Alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);

        Assert.Contains(harness.Alarms.Visible, row => row.Id == "2");
        Assert.Equal(2, harness.Alarms.ActiveCount);
        Assert.Equal("Humidity high", harness.Home.BannerTitle);
        Assert.Equal("Could not acknowledge the alarm.", harness.Alarms.ErrorText);
        Assert.True(harness.Alarms.HasError);

        api.FailAcknowledge = false;
        api.FailAcknowledgeAll = true;
        await harness.Alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        Assert.Equal("Could not acknowledge the alarms.", harness.Alarms.ErrorText);
        Assert.Equal(4, harness.Alarms.Visible.Count);
    }

    private sealed class AlarmHarness : IAsyncDisposable
    {
        private AlarmHarness(ScreenSession session, HomeViewModel home, AlarmsViewModel alarms, TopBarViewModel chrome)
        {
            Session = session;
            Home = home;
            Alarms = alarms;
            Chrome = chrome;
        }

        public ScreenSession Session { get; }
        public HomeViewModel Home { get; }
        public AlarmsViewModel Alarms { get; }
        public TopBarViewModel Chrome { get; }

        public static async Task<AlarmHarness> StartAsync(IHydroponicsApi api)
        {
            var chrome = new TopBarViewModel();
            var home = new HomeViewModel();
            var trends = new TrendsViewModel(chrome);
            var alarms = new AlarmsViewModel(chrome);
            var navigation = new NavigationService(
                home,
                trends,
                new ControlsViewModel(chrome),
                TestVideo.Create(chrome),
                alarms,
                new SystemViewModel(),
                new ProfileEditorViewModel(),
                new CalibrationViewModel(chrome),
                new CalibrationWizardViewModel(),
                chrome);
            var session = new ScreenSession(
                api,
                new MockLiveConnection(api as MockHydroponicsApi ?? new MockHydroponicsApi()),
                navigation,
                new InlineUiThread(),
                home,
                trends,
                new ControlsViewModel(chrome),
                alarms,
                new SystemViewModel(),
                new ProfileEditorViewModel(),
                chrome,
                new CalibrationViewModel(chrome),
                new CalibrationWizardViewModel(),
                new ScreenRefreshOptions());
            var harness = new AlarmHarness(session, home, alarms, chrome);
            await session.LoadAsync();
            navigation.Navigate(NavigationKeys.Alarms);
            await harness.WaitUntilAsync(() => alarms.Visible.Count > 0 || alarms.History.Count > 0);
            return harness;
        }

        public async Task WaitUntilAsync(Func<bool> condition)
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

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private sealed class CountingAcknowledgeApi : IHydroponicsApi
    {
        private readonly MockHydroponicsApi _inner;

        public CountingAcknowledgeApi(MockHydroponicsApi inner) => _inner = inner;

        public int AcknowledgeOneCalls { get; private set; }
        public int AcknowledgeAllCalls { get; private set; }
        public bool FailAcknowledge { get; set; }
        public bool FailAcknowledgeAll { get; set; }

        public Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken)
        {
            AcknowledgeOneCalls++;
            if (FailAcknowledge)
                throw new HttpRequestException("acknowledge failed");
            return _inner.AcknowledgeDashboardAlertAsync(id, cancellationToken);
        }

        public Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken)
        {
            AcknowledgeAllCalls++;
            if (FailAcknowledgeAll)
                throw new HttpRequestException("acknowledge all failed");
            return _inner.AcknowledgeAllDashboardAlertsAsync(cancellationToken);
        }

        public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken) => _inner.GetDashboardAsync(cancellationToken);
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
        public Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken) => _inner.GetAlertHistoryAsync(cancellationToken);
        public Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken) => _inner.GetHistoryRangeAsync(metric, range, cancellationToken);
        public Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken) => _inner.GetSystemStatusAsync(cancellationToken);
        public Task<Hydroponics.Core.Readings.CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken) => _inner.GetCurrentReadingsAsync(cancellationToken);
        public Task<Hydroponics.Core.Readings.MetricHistory> GetHistoryAsync(Hydroponics.Core.Readings.MetricId metric, DateTimeOffset from, DateTimeOffset to, string bucket, CancellationToken cancellationToken) => _inner.GetHistoryAsync(metric, from, to, bucket, cancellationToken);
        public Task<Hydroponics.Core.Readings.MetricHistory> GetHourlyHistoryAsync(Hydroponics.Core.Readings.MetricId metric, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => _inner.GetHourlyHistoryAsync(metric, from, to, cancellationToken);
        public Task<IReadOnlyList<Hydroponics.Core.Actuation.ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken) => _inner.GetActuatorsAsync(cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> SetPowerAsync(Hydroponics.Core.Actuation.ActuatorId id, bool on, CancellationToken cancellationToken) => _inner.SetPowerAsync(id, on, cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> SetManualOverrideAsync(Hydroponics.Core.Actuation.ActuatorId id, bool on, TimeSpan expiresIn, CancellationToken cancellationToken) => _inner.SetManualOverrideAsync(id, on, expiresIn, cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> StartTimedRunAsync(Hydroponics.Core.Actuation.ActuatorId id, TimeSpan duration, CancellationToken cancellationToken) => _inner.StartTimedRunAsync(id, duration, cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> SetRecurringCycleAsync(Hydroponics.Core.Actuation.ActuatorId id, TimeSpan onDuration, TimeSpan offDuration, CancellationToken cancellationToken) => _inner.SetRecurringCycleAsync(id, onDuration, offDuration, cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> CancelTimerAsync(Hydroponics.Core.Actuation.ActuatorId id, CancellationToken cancellationToken) => _inner.CancelTimerAsync(id, cancellationToken);
        public Task<Hydroponics.Core.Actuation.ActuatorState> ExtendTimerAsync(Hydroponics.Core.Actuation.ActuatorId id, TimeSpan additional, CancellationToken cancellationToken) => _inner.ExtendTimerAsync(id, additional, cancellationToken);
        public Task<IReadOnlyList<Hydroponics.Core.Scheduling.Schedule>> GetSchedulesAsync(CancellationToken cancellationToken) => _inner.GetSchedulesAsync(cancellationToken);
        public Task<Hydroponics.Core.Scheduling.Schedule> UpsertScheduleAsync(Hydroponics.Core.Scheduling.Schedule schedule, CancellationToken cancellationToken) => _inner.UpsertScheduleAsync(schedule, cancellationToken);
        public Task DeleteScheduleAsync(string id, CancellationToken cancellationToken) => _inner.DeleteScheduleAsync(id, cancellationToken);
        public Task<IReadOnlyList<Hydroponics.Core.Alarms.Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken) => _inner.GetAlarmsAsync(includeCleared, cancellationToken);
        public Task<Hydroponics.Core.Alarms.Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken) => _inner.AcknowledgeAlarmAsync(id, cancellationToken);
        public Task<Hydroponics.Core.Grow.GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken) => _inner.GetGrowProfilesAsync(cancellationToken);
        public Task<Hydroponics.Core.Grow.ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken) => _inner.GetActiveStageAsync(cancellationToken);
        public Task<Hydroponics.Core.Grow.ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken) => _inner.SetActiveStageAsync(stageId, cancellationToken);
        public Task<Hydroponics.Core.Devices.DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken) => _inner.GetDeviceHealthAsync(cancellationToken);
        public Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken) => _inner.GetSystemTimeAsync(cancellationToken);
        public Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken) => _inner.UpdateSystemTimeAsync(request, cancellationToken);
    }
}
