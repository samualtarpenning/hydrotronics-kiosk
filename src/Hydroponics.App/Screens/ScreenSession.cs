using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Boot;
using Hydroponics.App.Navigation;
using Hydroponics.App.Threading;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Time;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hydroponics.App.Screens;

/// <summary>
/// Loads the contract documents and keeps the screens in step with them.
/// </summary>
public sealed class ScreenSession : IBootProgress, IDisposable, IAsyncDisposable
{
    private readonly IHydroponicsApi _api;
    private readonly ILiveConnection _live;
    private readonly INavigationService _navigation;
    private readonly ScreenRefreshOptions _refresh;
    private readonly ILogger<ScreenSession> _logger;
    private readonly List<AlertDto> _alertHistory = [];
    private DashboardResponse? _lastDashboard;
    private IReadOnlyList<MetricInventoryDto>? _lastInventory;
    private SystemStatusDto? _lastStatus;
    private SystemLinkState _lastLink = SystemLinkState.Live;
    private IReadOnlyList<CalibrationRecordDto>? _lastCalibrations;
    private readonly IServerClock _clock;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _reloadLock = new();
    private readonly object _historyLock = new();
    private readonly IUiThread _ui;
    private readonly HomeViewModel _home;
    private readonly TrendsViewModel _trends;
    private readonly ControlsViewModel _controls;
    private readonly AlarmsViewModel _alarms;
    private readonly SystemViewModel _system;
    private readonly ProfileEditorViewModel _profiles;
    private readonly TopBarViewModel _chrome;
    private readonly CalibrationViewModel _calibration;
    private readonly CalibrationWizardViewModel _wizard;
    private readonly VideoViewModel? _video;
    private readonly Dictionary<string, SetpointDto> _setpoints = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, ActuatorCycleDto> _liveCycles = [];
    private readonly Dictionary<ActuatorId, Guid> _actuatorIds = new()
    {
        [ActuatorId.Lights] = DesignDashboard.LightsId,
        [ActuatorId.Pump] = DesignDashboard.PumpId,
        [ActuatorId.Fan] = DesignDashboard.FanId,
        [ActuatorId.Exhaust] = DesignDashboard.ExhaustId
    };
    private string? _selectedParameter;
    private DashboardMetricDto? _airMetric;
    private List<AirSample> _airSamples = [];
    private DateTimeOffset _airHistoryAt;
    private DateTimeOffset _homeHistoryAt;
    private DateTimeOffset _trendsHistoryAt;
    private Task? _reloadTask;
    private Task? _historyTask;
    private bool _reloadPending;
    private bool _historyPending;
    private bool _loaded;
    private bool _disposed;
    private LiveConnectionState _liveState = LiveConnectionState.Disconnected;

    public LiveConnectionState LiveState => _liveState;

    public bool HasFirstData => _lastDashboard is not null;

    public string ServerVersionText => _system.VersionText;

    public event EventHandler? Changed;

    public ScreenSession(
        IHydroponicsApi api,
        ILiveConnection live,
        INavigationService navigation,
        IUiThread ui,
        HomeViewModel home,
        TrendsViewModel trends,
        ControlsViewModel controls,
        AlarmsViewModel alarms,
        SystemViewModel system,
        ProfileEditorViewModel profiles,
        TopBarViewModel chrome,
        CalibrationViewModel calibration,
        CalibrationWizardViewModel wizard,
        ScreenRefreshOptions refresh,
        ILogger<ScreenSession>? logger = null,
        IServerClock? clock = null,
        VideoViewModel? video = null)
    {
        _api = api;
        _live = live;
        _navigation = navigation;
        _refresh = refresh;
        _logger = logger ?? NullLogger<ScreenSession>.Instance;
        _ui = ui;
        _home = home;
        _trends = trends;
        _controls = controls;
        _alarms = alarms;
        _system = system;
        _profiles = profiles;
        _chrome = chrome;
        _calibration = calibration;
        _wizard = wizard;
        _video = video;
        _clock = clock ?? new ServerClock();
        _clock.Changed += OnClockChanged;

        live.ReadingsReceived += (_, readings) =>
        {
            var combined = ScreenMapper.CombineAir(_airMetric, readings);
            if (combined is not null)
                _airMetric = combined;
            _ui.Post(() =>
            {
                ScreenMapper.ApplyAirQuality(_home, _airMetric, _airSamples, _clock.DisplayNow);
                ScreenMapper.ApplyLiveReadings(readings, _home);
                _system.ApplyLivePh(_home.Ph);
                _video?.ApplyTelemetryFromHome(_home);
            });
            _ = ReloadAsync();
            if (IsTrendsActive())
                _ = RefreshTrendsHistoryThrottledAsync();
        };
        live.StateChanged += OnLiveStateChanged;
        live.ActuatorStateChanged += (_, actuator) => _ui.Post(() =>
        {
            if (actuator.Cycle is not null)
                _liveCycles[actuator.Id] = actuator.Cycle;
            ScreenMapper.ApplyActuatorPayload(actuator, _home, _controls, _clock);
            _system.ApplyLiveActuator(actuator);
            _video?.ApplyActuator(actuator);
            _video?.ApplyTelemetryFromHome(_home);
        });
        live.ActuatorChanged += (_, _) => _ = ReloadAsync();
        live.AlarmChanged += (_, _) => _ = ReloadAsync();
        live.TimersUpdated += (_, _) => _ = ReloadAsync();
        // The hub pushes SystemStatusUpdated to the caller on connect and again after a restart reconnect.
        live.SystemStatusReceived += (_, status) => _ui.Post(() => ApplyStatus(status, SystemLinkState.Live));
        live.TimeUpdated += (_, time) => _ui.Post(() => _clock.Sync(time));
        live.LatchesUpdated += (_, _) => _ = ReloadAsync();
        live.RestartRecorded += (_, _) => _ = ReloadAsync();
        navigation.Navigated += (_, _) => _ui.Post(OnNavigated);
        trends.RangeChanged += (_, _) => _ = LoadHistoryAsync();
        profiles.ParameterSelected += (_, row) => _ui.Post(() => SelectParameter(row));
        profiles.SaveRequested += (_, _) => _ = SaveProfileAsync();
        profiles.RestoreRequested += (_, _) => _ = RestoreProfileAsync();
        controls.Send = SendAsync;
        alarms.Acknowledge = AcknowledgeAsync;
        alarms.AcknowledgeAllAlarms = AcknowledgeAllAsync;
        wizard.Advance = AdvanceWizardAsync;
        wizard.SkipStep = SkipWizardAsync;
        wizard.CancelSession = CancelWizardAsync;
        wizard.Finish = FinishWizardAsync;
        _liveState = live.State;
        _ui.Post(() => _system.ApplyLiveConnection(_liveState));
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var dash = await _api.GetDashboardAsync(cancellationToken).ConfigureAwait(false);
            var status = await _api.GetSystemStatusAsync(cancellationToken).ConfigureAwait(false);
            var profile = await _api.GetProfileAsync(cancellationToken).ConfigureAwait(false);
            var wizard = await _api.GetCalibrationWizardAsync(cancellationToken).ConfigureAwait(false);
            var calibrations = await _api.GetCalibrationsAsync(cancellationToken).ConfigureAwait(false);
            var inventory = await DliInventoryAsync(dash, cancellationToken).ConfigureAwait(false);
            var session = await CalibrationSessionAsync(cancellationToken).ConfigureAwait(false);
            var dosing = await DosingAsync(cancellationToken).ConfigureAwait(false);
            var readings = await CurrentReadingsAsync(cancellationToken).ConfigureAwait(false);
            var combined = AirSnapshot(dash, readings);
            if (combined is not null)
                _airMetric = combined;
            _ui.Post(() =>
            {
                ApplyDashboard(dash, inventory);
                ApplyStatus(status, SystemLinkState.Live);
                RememberProfile(profile);
                _lastCalibrations = calibrations;
                ScreenMapper.ApplyCalibrations(calibrations, _calibration, _clock);
                _system.ApplyCalibrations(calibrations);
                ScreenMapper.ApplyWizard(wizard, _wizard);
                if (session is not null)
                    ScreenMapper.ApplySession(session, _wizard);
                if (dosing is not null)
                    ScreenMapper.ApplyDosing(dosing, _wizard);
                ApplyLivePh();
                OnNavigated();
            });
            await RefreshHomeHistoryAsync(force: true).ConfigureAwait(false);
            await LoadHistoryAsync().ConfigureAwait(false);
            await RefreshAirHistoryAsync(force: true).ConfigureAwait(false);
            await LoadAlertHistoryAsync().ConfigureAwait(false);
        }
        finally
        {
            _loaded = true;
        }
    }

    private async Task RefreshHomeHistoryAsync(bool force)
    {
        if (!force && DateTimeOffset.UtcNow - _homeHistoryAt < TimeSpan.FromSeconds(30))
            return;

        try
        {
            var histories = await Task.WhenAll(
                _api.GetHistoryRangeAsync("temperature", "24h", _lifetime.Token),
                _api.GetHistoryRangeAsync("humidity", "24h", _lifetime.Token),
                _api.GetHistoryRangeAsync("vpd", "24h", _lifetime.Token),
                _api.GetHistoryRangeAsync("ph", "24h", _lifetime.Token)).ConfigureAwait(false);
            _ui.Post(() =>
            {
                ScreenMapper.ApplyHomeHistory(histories[0], _home.Temperature);
                ScreenMapper.ApplyHomeHistory(histories[1], _home.Humidity);
                ScreenMapper.ApplyHomeHistory(histories[2], _home.Vpd);
                ScreenMapper.ApplyHomeHistory(histories[3], _home.Ph);
            });
            _homeHistoryAt = DateTimeOffset.UtcNow;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Home history refresh failed");
        }
    }
    public async Task UseScenarioAsync(string mode, CancellationToken cancellationToken = default)
    {
        if (_api is MockHydroponicsApi mock)
            mock.DashboardMode = mode;
        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task ReloadAsync()
    {
        lock (_reloadLock)
        {
            if (_disposed)
                return Task.CompletedTask;
            if (_reloadTask is { IsCompleted: false })
            {
                _reloadPending = true;
                return _reloadTask;
            }

            _reloadTask = RunReloadAsync();
            return _reloadTask;
        }
    }

    private async Task RunReloadAsync()
    {
        while (true)
        {
            await ReloadCoreAsync().ConfigureAwait(false);
            lock (_reloadLock)
            {
                if (!_reloadPending || _disposed)
                {
                    _reloadPending = false;
                    _reloadTask = null;
                    return;
                }

                _reloadPending = false;
            }
        }
    }

    private async Task ReloadCoreAsync()
    {
        try
        {
            var dash = await _api.GetDashboardAsync(_lifetime.Token).ConfigureAwait(false);
            var inventory = await DliInventoryAsync(dash, _lifetime.Token).ConfigureAwait(false);
            var readings = await CurrentReadingsAsync(_lifetime.Token).ConfigureAwait(false);
            var combined = AirSnapshot(dash, readings);
            if (combined is not null)
                _airMetric = combined;
            _ui.Post(() => ApplyDashboard(dash, inventory));
            await RefreshHomeHistoryAsync(force: false).ConfigureAwait(false);
            await RefreshAirHistoryAsync(force: false).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            // Keep the last dashboard on screen. The next live event or reconnect retries.
        }
    }

    private void OnNavigated()
    {
        var key = _navigation.CurrentKey;
        _chrome.ShowBack = key == NavigationKeys.Calibration;
        _chrome.SelectedKey = key == NavigationKeys.Calibration ? NavigationKeys.Controls : key;
        var onControls = key == NavigationKeys.Controls;
        var held = onControls && _controls.PumpHeldOff;
        var starting = onControls && _controls.IsStartingUp;
        _chrome.ShowTrailing = held || starting;
        _chrome.TrailingIsWarning = held;
        _chrome.TrailingIsAccent = starting && !held;
        _chrome.TrailingText = held ? "Pump held off" : starting ? "Starting up" : "";
        if (_navigation.CurrentKey == NavigationKeys.Trends)
        {
            if (!string.IsNullOrWhiteSpace(_navigation.Argument))
                _trends.MetricKey = NormalizeMetricKey(_navigation.Argument!);
            _ = LoadHistoryAsync();
        }

        if (key == NavigationKeys.Alarms)
            _ = LoadAlertHistoryAsync();

        if (key == NavigationKeys.CalibrationWizard && !_wizard.SessionBound)
            _ = EnsureWizardSessionAsync();

        _video?.SetVisible(key == NavigationKeys.Video);
        if (key == NavigationKeys.Video)
            _video?.ApplyTelemetryFromHome(_home);
    }

    private async Task<CalibrationSessionDto?> CalibrationSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var session = await _api.GetCalibrationSessionAsync(cancellationToken).ConfigureAwait(false);
            if (session is null && _navigation.CurrentKey == NavigationKeys.CalibrationWizard)
                session = await _api.StartCalibrationSessionAsync(new CalibrationSessionStartRequest { PerformedBy = "sam" }, cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static DashboardMetricDto? AirSnapshot(DashboardResponse dash, CurrentReadings? current)
    {
        var fromDashboard = ScreenMapper.CombineAir(ScreenMapper.AirMetric(dash), ReadingPayload.FromReadings(dash.Readings));
        return ScreenMapper.CombineAir(fromDashboard, current);
    }

    private async Task<CurrentReadings?> CurrentReadingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _api.GetCurrentReadingsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<DosingStatusDto?> DosingAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _api.GetDosingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task EnsureWizardSessionAsync()
    {
        try
        {
            var session = await _api.GetCalibrationSessionAsync(CancellationToken.None).ConfigureAwait(false);
            session ??= await _api.StartCalibrationSessionAsync(new CalibrationSessionStartRequest { PerformedBy = "sam" }, CancellationToken.None).ConfigureAwait(false);
            var dosing = await _api.GetDosingAsync(CancellationToken.None).ConfigureAwait(false);
            _ui.Post(() =>
            {
                ScreenMapper.ApplySession(session, _wizard);
                ScreenMapper.ApplyDosing(dosing, _wizard);
                ApplyLivePh();
            });
        }
        catch (Exception)
        {
        }
    }

    private void ApplyLivePh()
    {
        if (_home.Ph.IsInstalled && _home.Ph.ValueText is { Length: > 0 } value && value is not "—" and not "--")
        {
            _wizard.LiveFromBackend = true;
            _wizard.LiveText = value;
        }
    }

    private async Task AdvanceWizardAsync()
    {
        try
        {
            var session = await _api.AdvanceCalibrationSessionAsync(CancellationToken.None).ConfigureAwait(false);
            await ShowSessionAsync(session).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    private async Task SkipWizardAsync()
    {
        try
        {
            var session = await _api.SkipCalibrationSessionAsync(CancellationToken.None).ConfigureAwait(false);
            await ShowSessionAsync(session).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    private async Task CancelWizardAsync()
    {
        try
        {
            var session = await _api.CancelCalibrationSessionAsync(CancellationToken.None).ConfigureAwait(false);
            await ShowSessionAsync(session).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    private async Task FinishWizardAsync()
    {
        try
        {
            var session = await _api.FinishCalibrationSessionAsync(CancellationToken.None).ConfigureAwait(false);
            await ShowSessionAsync(session).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    private async Task ShowSessionAsync(CalibrationSessionDto session)
    {
        var dosing = await DosingAsync(CancellationToken.None).ConfigureAwait(false);
        var calibrations = await _api.GetCalibrationsAsync(CancellationToken.None).ConfigureAwait(false);
        _ui.Post(() =>
        {
            ScreenMapper.ApplySession(session, _wizard);
            if (dosing is not null)
                ScreenMapper.ApplyDosing(dosing, _wizard);
            _lastCalibrations = calibrations;
            ScreenMapper.ApplyCalibrations(calibrations, _calibration, _clock);
            _system.ApplyCalibrations(calibrations);
        });
    }

    private async Task RefreshAirHistoryAsync(bool force)
    {
        if (!force && DateTimeOffset.UtcNow - _airHistoryAt < TimeSpan.FromSeconds(30) && _airSamples.Count > 0)
        {
            _ui.Post(() => ScreenMapper.ApplyAirQuality(_home, _airMetric, _airSamples, _clock.DisplayNow));
            return;
        }

        try
        {
            var history = await _api.GetHistoryRangeAsync(AirQualityReading.MetricName, "24h", CancellationToken.None).ConfigureAwait(false);
            var samples = AirQualityReading.Samples(history);
            _ui.Post(() =>
            {
                _airSamples = samples;
                _airHistoryAt = DateTimeOffset.UtcNow;
                ScreenMapper.ApplyAirQuality(_home, _airMetric, samples, _clock.DisplayNow, history);
            });
        }
        catch (Exception)
        {
            _ui.Post(() => ScreenMapper.ApplyAirQuality(_home, _airMetric, _airSamples, _clock.DisplayNow));
        }
    }

    private Task LoadHistoryAsync()
    {
        lock (_historyLock)
        {
            if (_disposed)
                return Task.CompletedTask;
            if (_historyTask is { IsCompleted: false })
            {
                _historyPending = true;
                return _historyTask;
            }

            _historyTask = RunHistoryAsync();
            return _historyTask;
        }
    }

    private async Task RunHistoryAsync()
    {
        while (true)
        {
            await LoadHistoryCoreAsync().ConfigureAwait(false);
            lock (_historyLock)
            {
                if (!_historyPending || _disposed)
                {
                    _historyPending = false;
                    _historyTask = null;
                    return;
                }

                _historyPending = false;
            }
        }
    }

    private async Task LoadHistoryCoreAsync()
    {
        try
        {
            var metricKey = _trends.MetricKey;
            var historyMetric = AirQualityReading.IsName(metricKey) ? AirQualityReading.MetricName : metricKey;
            var history = await _api.GetHistoryRangeAsync(historyMetric, _trends.RangeKey, _lifetime.Token).ConfigureAwait(false);
            if (AirQualityReading.IsName(metricKey))
                _ui.Post(() => ScreenMapper.ApplyAirTrend(_trends, _airMetric, history, _clock.DisplayNow));
            else
                _ui.Post(() => ScreenMapper.ApplyHistory(history, _trends, _clock));
            _trendsHistoryAt = DateTimeOffset.UtcNow;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Trends history refresh failed");
        }
    }

    private async Task RefreshTrendsHistoryThrottledAsync()
    {
        if (DateTimeOffset.UtcNow - _trendsHistoryAt < Positive(_refresh.TrendsHistoryThrottle, TimeSpan.FromSeconds(30)))
            return;
        await LoadHistoryAsync().ConfigureAwait(false);
    }

    private void OnLiveStateChanged(object? sender, LiveConnectionState state)
    {
        _liveState = state;
        _ui.Post(() =>
        {
            _system.ApplyLiveConnection(state);
            Changed?.Invoke(this, EventArgs.Empty);
        });
        if (state != LiveConnectionState.Connected || !_loaded || _disposed)
            return;
        _ = ResyncAsync();
    }

    private async Task ResyncAsync()
    {
        await ReloadAsync().ConfigureAwait(false);
        await RefreshAirHistoryAsync(force: true).ConfigureAwait(false);
        await LoadHistoryAsync().ConfigureAwait(false);
        await LoadAlertHistoryAsync().ConfigureAwait(false);
    }

    private bool IsTrendsActive() => _navigation.CurrentKey == NavigationKeys.Trends;

    private static string NormalizeMetricKey(string key)
    {
        var trimmed = key.Trim();
        return AirQualityReading.IsName(trimmed) ? AirQualityReading.MetricName : trimmed.ToLowerInvariant();
    }

    private static TimeSpan Positive(TimeSpan value, TimeSpan fallback) =>
        value > TimeSpan.Zero ? value : fallback;

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _clock.Changed -= OnClockChanged;
        _live.StateChanged -= OnLiveStateChanged;
        _video?.SetVisible(false);
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<IReadOnlyList<MetricInventoryDto>?> DliInventoryAsync(DashboardResponse dash, CancellationToken cancellationToken)
    {
        if (dash.Metrics.Any(metric => metric.Metric.Equals("dli", StringComparison.OrdinalIgnoreCase)))
            return null;
        try
        {
            return await _api.GetMetricsAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return [];
        }
    }

    private async Task LoadAlertHistoryAsync()
    {
        try
        {
            var history = await _api.GetAlertHistoryAsync(_lifetime.Token).ConfigureAwait(false);
            _alertHistory.Clear();
            _alertHistory.AddRange(history);
            _ui.Post(ApplyAlarmHistory);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Alert history refresh failed");
        }
    }

    private void ApplyAlarmHistory()
    {
        var merged = new List<AlertDto>(_alertHistory);
        if (_lastDashboard is not null)
            merged.AddRange(_lastDashboard.ActiveAlerts.Where(alert => alert.AcknowledgedAt is not null || alert.ClearedAt is not null || !alert.Active));
        ScreenMapper.ApplyAlarmHistory(_alarms, merged, _clock);
        _system.SetRecentAlertHistory(ScreenMapper.MapAcknowledgedAlertHistory(_alertHistory, _clock));
    }

    private void OnClockChanged(object? sender, EventArgs e) => _ui.Post(RefreshFromClock);

    private int _refreshingClock;

    private void RefreshFromClock()
    {
        if (Interlocked.Exchange(ref _refreshingClock, 1) == 1)
            return;
        try
        {
            _system.RefreshDisplayedTime();
            if (_lastDashboard is not null)
                PaintDashboard(_lastDashboard, _lastInventory);
            if (_lastStatus is not null)
                PaintStatus();
            ScreenMapper.ApplyAirQuality(_home, _airMetric, _airSamples, _clock.DisplayNow);
            if (_lastCalibrations is not null)
                ScreenMapper.ApplyCalibrations(_lastCalibrations, _calibration, _clock);
            _system.ApplyCalibrations(_lastCalibrations);
        }
        finally
        {
            Interlocked.Exchange(ref _refreshingClock, 0);
        }
    }

    private void ApplyStatus(SystemStatusDto status, SystemLinkState link)
    {
        _lastStatus = status;
        _lastLink = link;
        if (status.Time is not null)
            _clock.Sync(status);
        else
            PaintStatus();
    }

    private void PaintStatus()
    {
        if (_lastStatus is null)
            return;
        var now = _clock.UtcNow.UtcDateTime;
        _system.Apply(_lastStatus, _lastLink, now, now);
        _system.ApplyLiveConnection(_liveState);
        _system.RefreshDisplayedTime();
    }

    private void ApplyDashboard(DashboardResponse dash, IReadOnlyList<MetricInventoryDto>? inventory)
    {
        _lastDashboard = dash;
        _lastInventory = inventory;
        _clock.Sync(dash);
        PaintDashboard(dash, inventory);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void PaintDashboard(DashboardResponse dash, IReadOnlyList<MetricInventoryDto>? inventory)
    {
        RememberActuators(dash);
        ScreenMapper.ApplyDashboard(dash, _home, _controls, _alarms, _chrome, _system, _profiles, _liveCycles, _clock);
        _video?.ApplyTelemetryFromHome(_home);
        if (_video is not null)
            _system.ApplyCameraDiagnostic(_video.CameraDiagnostic);
        ApplyAlarmHistory();
        SignalAlarmWaiters();
        if (inventory is not null)
            ScreenMapper.ApplyDliInventory(inventory, _home, _trends);
        else
            _trends.DliText = _home.Dli.IsInstalled ? _home.Dli.ValueText : "Not installed";
        _system.ApplyLiveConnection(_liveState);
    }

    private void RememberActuators(DashboardResponse dash)
    {
        foreach (var actuator in dash.Actuators)
        {
            var id = Hydroponics.Core.Actuation.ActuatorKinds.ToId(actuator.Kind);
            if (id is ActuatorId known)
                _actuatorIds[known] = actuator.Id;
        }
    }

    private void RememberProfile(ProfileDocument profile)
    {
        _setpoints.Clear();
        foreach (var setpoint in profile.Setpoints)
            _setpoints[setpoint.Key] = setpoint;
        ScreenMapper.ApplyProfile(profile, _profiles, _selectedParameter);
        _selectedParameter = _profiles.Parameters.FirstOrDefault(item => item.IsSelected)?.Key;
    }

    private void SelectParameter(ProfileParamViewModel row)
    {
        _selectedParameter = row.Key;
        if (!row.HasTargets)
        {
            ScreenMapper.ShowAirQualityParameter(_profiles, row);
            return;
        }

        if (_setpoints.TryGetValue(row.Key, out var setpoint))
            ScreenMapper.ShowParameter(_profiles, row, setpoint);
    }

    private async Task SaveProfileAsync()
    {
        if (_selectedParameter is null || !_setpoints.TryGetValue(_selectedParameter, out var current))
            return;
        var request = new SetpointWriteRequest { Setpoints = [ScreenMapper.ToWrite(current, _profiles)] };
        var saved = await _api.SaveProfileSetpointsAsync(request, CancellationToken.None).ConfigureAwait(false);
        ProfileDocument profile;
        try
        {
            profile = await _api.GetProfileAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            profile = saved;
        }

        _ui.Post(() => RememberProfile(profile));
    }

    private async Task RestoreProfileAsync()
    {
        var profile = await _api.RestoreProfileDefaultsAsync(CancellationToken.None).ConfigureAwait(false);
        _ui.Post(() => RememberProfile(profile));
    }

    private async Task SendAsync(ActuatorId id, string command)
    {
        if (!_actuatorIds.TryGetValue(id, out var guid))
            return;
        var card = Card(id);
        var on = command switch
        {
            "off" => false,
            "on" => true,
            _ => card?.IsOn ?? true
        };
        if (command == "auto")
            await _api.ClearOverrideAsync(guid, CancellationToken.None).ConfigureAwait(false);
        else
        {
            var request = new OverrideRequest { On = on };
            if (_controls.OverrideUntil || command == "until-auto")
                request.UntilAuto = true;
            else if (_controls.Override60 || command == "manual-60")
                request.DurationSeconds = 3600;
            await _api.SetOverrideAsync(guid, request, CancellationToken.None).ConfigureAwait(false);
        }

        await ReloadAsync().ConfigureAwait(false);
    }

    private DeviceCardViewModel? Card(ActuatorId id) => id switch
    {
        ActuatorId.Lights => _controls.Lights,
        ActuatorId.Pump => _controls.Pumps,
        ActuatorId.Fan => _controls.Fans,
        ActuatorId.Exhaust => _controls.Exhaust,
        _ => null
    };

    private async Task AcknowledgeAsync(string id, CancellationToken cancellationToken)
    {
        if (!long.TryParse(id, out var alertId))
            return;
        try
        {
            await _api.AcknowledgeDashboardAlertAsync(alertId, cancellationToken).ConfigureAwait(false);
            await WaitForAlarmsAsync(() => _alarms.Rows.All(row => row.Id != id), cancellationToken).ConfigureAwait(false);
            await LoadAlertHistoryAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Acknowledging alert {AlertId} failed", alertId);
            throw;
        }
    }

    private async Task AcknowledgeAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _api.AcknowledgeAllDashboardAlertsAsync(cancellationToken).ConfigureAwait(false);
            await WaitForAlarmsAsync(() => _alarms.Rows.Count == 0, cancellationToken).ConfigureAwait(false);
            await LoadAlertHistoryAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Acknowledging all alerts failed");
            throw;
        }
    }

    private readonly List<TaskCompletionSource> _alarmWaiters = [];

    private void SignalAlarmWaiters()
    {
        TaskCompletionSource[] waiters;
        lock (_alarmWaiters)
        {
            waiters = [.. _alarmWaiters];
            _alarmWaiters.Clear();
        }

        foreach (var waiter in waiters)
            waiter.TrySetResult();
    }

    private Task<bool> AlarmsSettledAsync(Func<bool> settled)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(() =>
        {
            try
            {
                tcs.TrySetResult(settled());
            }
            catch (Exception exception)
            {
                tcs.TrySetException(exception);
            }
        });
        return tcs.Task;
    }

    private Task RegisterAlarmWaiter()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_alarmWaiters)
            _alarmWaiters.Add(tcs);
        return tcs.Task;
    }

    /// <summary>
    /// The acknowledge call only asks the server. The alarm leaves Active when the
    /// live connection delivers the updated dashboard, the same path used today.
    /// </summary>
    private async Task WaitForAlarmsAsync(Func<bool> settled, CancellationToken cancellationToken)
    {
        var painted = RegisterAlarmWaiter();
        await ReloadAsync().ConfigureAwait(false);
        while (!await AlarmsSettledAsync(settled).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            painted = RegisterAlarmWaiter();
            if (await AlarmsSettledAsync(settled).ConfigureAwait(false))
                return;
            await painted.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
