using Hydroponics.ApiClient.Mock;
using Hydroponics.ApiClient.SignalR;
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
using Microsoft.AspNetCore.SignalR.Client;

namespace Hydroponics.Tests;

public class SessionRefreshTests
{
    [Fact]
    public void SignalR_retry_policy_never_gives_up_and_caps_at_thirty_seconds()
    {
        var policy = new LiveHubRetryPolicy();
        Assert.Equal(TimeSpan.Zero, policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 0 }));
        Assert.Equal(TimeSpan.FromSeconds(2), policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 1 }));
        Assert.Equal(TimeSpan.FromSeconds(5), policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 2 }));
        Assert.Equal(TimeSpan.FromSeconds(10), policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 3 }));
        Assert.Equal(TimeSpan.FromSeconds(30), policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 4 }));

        for (var attempt = 0; attempt < 40; attempt++)
        {
            var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = attempt });
            Assert.NotNull(delay);
            Assert.InRange(delay.Value, TimeSpan.Zero, TimeSpan.FromSeconds(30));
        }
    }

    [Fact]
    public async Task Reconnect_to_connected_reloads_dashboard_and_trends_history()
    {
        await using var harness = await Harness.StartAsync();
        harness.Navigation.Navigate(NavigationKeys.Trends);
        await harness.WaitForHistoryAsync("humidity", 1);

        var dashboards = harness.Api.DashboardCalls;
        var humidity = harness.Api.HistoryCalls("humidity");
        harness.Live.SimulateState(LiveConnectionState.Reconnecting);
        harness.Live.SimulateState(LiveConnectionState.Connected);

        await harness.WaitUntilAsync(() => harness.Api.DashboardCalls > dashboards);
        await harness.WaitUntilAsync(() => harness.Api.HistoryCalls("humidity") > humidity);
        Assert.Equal("72.4", harness.Home.Temperature.ValueText);
    }

    [Fact]
    public async Task Navigating_to_trends_without_an_argument_reloads_history()
    {
        await using var harness = await Harness.StartAsync();
        var before = harness.Api.HistoryCalls("humidity");

        harness.Navigation.Navigate(NavigationKeys.Trends);
        await harness.WaitUntilAsync(() => harness.Api.HistoryCalls("humidity") > before);
        Assert.Equal("humidity", harness.Trends.MetricKey);

        harness.Navigation.Navigate(NavigationKeys.Home);
        harness.Navigation.Navigate(NavigationKeys.Trends, "TEMPERATURE");
        await harness.WaitUntilAsync(() => harness.Api.HistoryCalls("temperature") > 0);
        Assert.Equal("temperature", harness.Trends.MetricKey);
    }

    [Fact]
    public async Task Live_readings_refresh_trends_history_at_most_once_per_throttle()
    {
        await using var harness = await Harness.StartAsync(throttle: TimeSpan.FromMilliseconds(250));
        harness.Navigation.Navigate(NavigationKeys.Trends);
        await harness.WaitForHistoryAsync("humidity", 1);
        await Task.Delay(300);

        var before = harness.Api.HistoryCalls("humidity");
        harness.Live.PublishReadings();
        await harness.WaitUntilAsync(() => harness.Api.HistoryCalls("humidity") > before);

        var afterFirst = harness.Api.HistoryCalls("humidity");
        harness.Live.PublishReadings();
        await Task.Delay(80);
        Assert.Equal(afterFirst, harness.Api.HistoryCalls("humidity"));

        await Task.Delay(300);
        harness.Live.PublishReadings();
        await harness.WaitUntilAsync(() => harness.Api.HistoryCalls("humidity") > afterFirst);
    }

    [Fact]
    public async Task Failed_refresh_keeps_the_last_home_values()
    {
        await using var harness = await Harness.StartAsync();
        Assert.Equal("72.4", harness.Home.Temperature.ValueText);
        Assert.True(harness.Home.Temperature.IsInstalled);

        harness.Api.FailDashboard = true;
        var dashboards = harness.Api.DashboardCalls;
        harness.Live.SimulateState(LiveConnectionState.Reconnecting);
        harness.Live.SimulateState(LiveConnectionState.Connected);
        await harness.WaitUntilAsync(() => harness.Api.DashboardCalls > dashboards);

        Assert.Equal("72.4", harness.Home.Temperature.ValueText);
        Assert.True(harness.Home.Temperature.IsInstalled);
        Assert.NotEqual("—", harness.Home.Humidity.ValueText);
    }

    private sealed class Harness : IAsyncDisposable
    {
        private Harness(
            CountingApi api,
            FakeLiveConnection live,
            NavigationService navigation,
            ScreenSession session,
            HomeViewModel home,
            TrendsViewModel trends)
        {
            Api = api;
            Live = live;
            Navigation = navigation;
            Session = session;
            Home = home;
            Trends = trends;
        }

        public CountingApi Api { get; }
        public FakeLiveConnection Live { get; }
        public NavigationService Navigation { get; }
        public ScreenSession Session { get; }
        public HomeViewModel Home { get; }
        public TrendsViewModel Trends { get; }

        public static async Task<Harness> StartAsync(TimeSpan? throttle = null)
        {
            var clock = new ManualClock(new DateTimeOffset(2026, 12, 18, 18, 0, 0, TimeSpan.Zero));
            var api = new CountingApi(new MockHydroponicsApi(clock));
            var live = new FakeLiveConnection();
            var chrome = new TopBarViewModel();
            var home = new HomeViewModel();
            var trends = new TrendsViewModel(chrome);
            var navigation = new NavigationService(
                home,
                trends,
                new ControlsViewModel(chrome),
                TestVideo.Create(chrome),
                new AlarmsViewModel(chrome),
                new SystemViewModel(),
                new ProfileEditorViewModel(),
                new CalibrationViewModel(chrome),
                new CalibrationWizardViewModel(),
                chrome);
            var session = new ScreenSession(
                api,
                live,
                navigation,
                new InlineUiThread(),
                home,
                trends,
                new ControlsViewModel(chrome),
                new AlarmsViewModel(chrome),
                new SystemViewModel(),
                new ProfileEditorViewModel(),
                chrome,
                new CalibrationViewModel(chrome),
                new CalibrationWizardViewModel(),
                new ScreenRefreshOptions
                {
                    TrendsHistoryThrottle = throttle ?? TimeSpan.FromSeconds(30)
                });
            var harness = new Harness(api, live, navigation, session, home, trends);
            await session.LoadAsync();
            return harness;
        }

        public Task WaitForHistoryAsync(string metric, int minimum) =>
            WaitUntilAsync(() => Api.HistoryCalls(metric) >= minimum);

        public async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                    return;
                await Task.Delay(20);
            }

            Assert.True(condition(), "Timed out waiting for the screen session to refresh.");
        }

        public async ValueTask DisposeAsync() => await Session.DisposeAsync();
    }

    private sealed class FakeLiveConnection : ILiveConnection
    {
        private LiveConnectionState _state = LiveConnectionState.Disconnected;

        public LiveConnectionState State => _state;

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

        public Task StartAsync(CancellationToken cancellationToken)
        {
            SimulateState(LiveConnectionState.Connected);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            SimulateState(LiveConnectionState.Disconnected);
            return Task.CompletedTask;
        }

        public void SimulateState(LiveConnectionState state)
        {
            if (_state == state)
                return;
            _state = state;
            StateChanged?.Invoke(this, state);
        }

        public void PublishReadings() =>
            ReadingsReceived?.Invoke(this, new CurrentReadings { Timestamp = DateTimeOffset.UtcNow, Metrics = [] });
    }

    private sealed class CountingApi : IHydroponicsApi
    {
        private readonly MockHydroponicsApi _inner;
        private readonly object _gate = new();
        private readonly Dictionary<string, int> _history = new(StringComparer.OrdinalIgnoreCase);

        public CountingApi(MockHydroponicsApi inner) => _inner = inner;

        public int DashboardCalls { get; private set; }

        public bool FailDashboard { get; set; }

        public int HistoryCalls(string metric)
        {
            lock (_gate)
                return _history.TryGetValue(metric, out var count) ? count : 0;
        }

        public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken)
        {
            lock (_gate)
                DashboardCalls++;
            if (FailDashboard)
                throw new HttpRequestException("dashboard unavailable");
            return _inner.GetDashboardAsync(cancellationToken);
        }

        public Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken)
        {
            lock (_gate)
                _history[metric] = HistoryCalls(metric) + 1;
            return _inner.GetHistoryRangeAsync(metric, range, cancellationToken);
        }

        public Task<IReadOnlyList<MetricInventoryDto>> GetMetricsAsync(CancellationToken cancellationToken) =>
            _inner.GetMetricsAsync(cancellationToken);

        public Task<ProfileDocument> GetProfileAsync(CancellationToken cancellationToken) =>
            _inner.GetProfileAsync(cancellationToken);

        public Task<ProfileDocument> SaveProfileSetpointsAsync(SetpointWriteRequest request, CancellationToken cancellationToken) =>
            _inner.SaveProfileSetpointsAsync(request, cancellationToken);

        public Task<ProfileDocument> RestoreProfileDefaultsAsync(CancellationToken cancellationToken) =>
            _inner.RestoreProfileDefaultsAsync(cancellationToken);

        public Task<CalibrationWizardDto> GetCalibrationWizardAsync(CancellationToken cancellationToken) =>
            _inner.GetCalibrationWizardAsync(cancellationToken);

        public Task<CalibrationSessionDto?> GetCalibrationSessionAsync(CancellationToken cancellationToken) =>
            _inner.GetCalibrationSessionAsync(cancellationToken);

        public Task<CalibrationSessionDto> StartCalibrationSessionAsync(CalibrationSessionStartRequest request, CancellationToken cancellationToken) =>
            _inner.StartCalibrationSessionAsync(request, cancellationToken);

        public Task<CalibrationSessionDto> AdvanceCalibrationSessionAsync(CancellationToken cancellationToken) =>
            _inner.AdvanceCalibrationSessionAsync(cancellationToken);

        public Task<CalibrationSessionDto> SkipCalibrationSessionAsync(CancellationToken cancellationToken) =>
            _inner.SkipCalibrationSessionAsync(cancellationToken);

        public Task<CalibrationSessionDto> CancelCalibrationSessionAsync(CancellationToken cancellationToken) =>
            _inner.CancelCalibrationSessionAsync(cancellationToken);

        public Task<CalibrationSessionDto> FinishCalibrationSessionAsync(CancellationToken cancellationToken) =>
            _inner.FinishCalibrationSessionAsync(cancellationToken);

        public Task<DosingStatusDto> GetDosingAsync(CancellationToken cancellationToken) =>
            _inner.GetDosingAsync(cancellationToken);

        public Task<IReadOnlyList<CalibrationRecordDto>> GetCalibrationsAsync(CancellationToken cancellationToken) =>
            _inner.GetCalibrationsAsync(cancellationToken);

        public Task SetOverrideAsync(Guid actuatorId, OverrideRequest request, CancellationToken cancellationToken) =>
            _inner.SetOverrideAsync(actuatorId, request, cancellationToken);

        public Task ClearOverrideAsync(Guid actuatorId, CancellationToken cancellationToken) =>
            _inner.ClearOverrideAsync(actuatorId, cancellationToken);

        public Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken) =>
            _inner.AcknowledgeDashboardAlertAsync(id, cancellationToken);

        public Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken) =>
            _inner.AcknowledgeAllDashboardAlertsAsync(cancellationToken);

        public Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken) =>
            _inner.GetAlertHistoryAsync(cancellationToken);

        public Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken) =>
            _inner.GetSystemStatusAsync(cancellationToken);

        public Task<CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken) =>
            _inner.GetCurrentReadingsAsync(cancellationToken);

        public Task<MetricHistory> GetHistoryAsync(MetricId metric, DateTimeOffset from, DateTimeOffset to, string bucket, CancellationToken cancellationToken) =>
            _inner.GetHistoryAsync(metric, from, to, bucket, cancellationToken);

        public Task<MetricHistory> GetHourlyHistoryAsync(MetricId metric, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            _inner.GetHourlyHistoryAsync(metric, from, to, cancellationToken);

        public Task<IReadOnlyList<ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken) =>
            _inner.GetActuatorsAsync(cancellationToken);

        public Task<ActuatorState> SetPowerAsync(ActuatorId id, bool on, CancellationToken cancellationToken) =>
            _inner.SetPowerAsync(id, on, cancellationToken);

        public Task<ActuatorState> SetManualOverrideAsync(ActuatorId id, bool on, TimeSpan expiresIn, CancellationToken cancellationToken) =>
            _inner.SetManualOverrideAsync(id, on, expiresIn, cancellationToken);

        public Task<ActuatorState> StartTimedRunAsync(ActuatorId id, TimeSpan duration, CancellationToken cancellationToken) =>
            _inner.StartTimedRunAsync(id, duration, cancellationToken);

        public Task<ActuatorState> SetRecurringCycleAsync(ActuatorId id, TimeSpan onDuration, TimeSpan offDuration, CancellationToken cancellationToken) =>
            _inner.SetRecurringCycleAsync(id, onDuration, offDuration, cancellationToken);

        public Task<ActuatorState> CancelTimerAsync(ActuatorId id, CancellationToken cancellationToken) =>
            _inner.CancelTimerAsync(id, cancellationToken);

        public Task<ActuatorState> ExtendTimerAsync(ActuatorId id, TimeSpan additional, CancellationToken cancellationToken) =>
            _inner.ExtendTimerAsync(id, additional, cancellationToken);

        public Task<IReadOnlyList<Schedule>> GetSchedulesAsync(CancellationToken cancellationToken) =>
            _inner.GetSchedulesAsync(cancellationToken);

        public Task<Schedule> UpsertScheduleAsync(Schedule schedule, CancellationToken cancellationToken) =>
            _inner.UpsertScheduleAsync(schedule, cancellationToken);

        public Task DeleteScheduleAsync(string id, CancellationToken cancellationToken) =>
            _inner.DeleteScheduleAsync(id, cancellationToken);

        public Task<IReadOnlyList<Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken) =>
            _inner.GetAlarmsAsync(includeCleared, cancellationToken);

        public Task<Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken) =>
            _inner.AcknowledgeAlarmAsync(id, cancellationToken);

        public Task<GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken) =>
            _inner.GetGrowProfilesAsync(cancellationToken);

        public Task<ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken) =>
            _inner.GetActiveStageAsync(cancellationToken);

        public Task<ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken) =>
            _inner.SetActiveStageAsync(stageId, cancellationToken);

        public Task<DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken) =>
            _inner.GetDeviceHealthAsync(cancellationToken);

        public Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken) =>
            _inner.GetSystemTimeAsync(cancellationToken);

        public Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken) =>
            _inner.UpdateSystemTimeAsync(request, cancellationToken);
    }
}
