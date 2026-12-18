using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Readings;

namespace Hydroponics.ApiClient.Mock;

/// <summary>
/// Reports Connected as soon as it starts, and forwards mock events. There is no socket.
/// </summary>
public sealed class MockLiveConnection : ILiveConnection
{
    private readonly MockHydroponicsApi _api;
    private readonly object _gate = new();
    private CancellationTokenSource? _poll;
    private Task? _pollTask;
    private bool _subscribed;
    private LiveConnectionState _state = LiveConnectionState.Disconnected;

    public MockLiveConnection(MockHydroponicsApi api)
    {
        _api = api;
    }

    public LiveConnectionState State
    {
        get
        {
            lock (_gate)
                return _state;
        }
    }

    public event EventHandler<LiveConnectionState>? StateChanged;

    public event EventHandler<CurrentReadings>? ReadingsReceived;

    public event EventHandler<ActuatorState>? ActuatorChanged;

    public event EventHandler<ActuatorDto>? ActuatorStateChanged;

    public void PublishActuator(ActuatorDto actuator) => ActuatorStateChanged?.Invoke(this, actuator);

    public event EventHandler<Alarm>? AlarmChanged;

    public event EventHandler<DeviceHealthReport>? HealthChanged;

    public event EventHandler<SystemStatusDto>? SystemStatusReceived;

    public event EventHandler? TimersUpdated;

    public event EventHandler<IReadOnlyList<LatchDto>>? LatchesUpdated;

    public event EventHandler<RestartRecordDto>? RestartRecorded;

    public event EventHandler<SystemTimeDto>? TimeUpdated;

    public void PublishSystemStatus(SystemStatusDto status) => SystemStatusReceived?.Invoke(this, status);

    public void PublishTime(SystemTimeDto time) => TimeUpdated?.Invoke(this, time);

    public void PublishTimers() => TimersUpdated?.Invoke(this, EventArgs.Empty);

    public void PublishLatches(IReadOnlyList<LatchDto> latches) => LatchesUpdated?.Invoke(this, latches);

    public void PublishRestart(RestartRecordDto row) => RestartRecorded?.Invoke(this, row);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_state is LiveConnectionState.Connected or LiveConnectionState.Connecting)
                return;
        }

        SetState(LiveConnectionState.Connecting);
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();

        Subscribe();
        SetState(LiveConnectionState.Connected);
        TimeUpdated?.Invoke(this, await _api.GetSystemTimeAsync(cancellationToken).ConfigureAwait(false));
        ReadingsReceived?.Invoke(this, await _api.GetCurrentReadingsAsync(cancellationToken).ConfigureAwait(false));
        HealthChanged?.Invoke(this, await _api.GetDeviceHealthAsync(cancellationToken).ConfigureAwait(false));

        var poll = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_gate)
            _poll = poll;

        _pollTask = PollAsync(poll.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        CancellationTokenSource? poll;
        Task? pollTask;
        lock (_gate)
        {
            poll = _poll;
            pollTask = _pollTask;
            _poll = null;
            _pollTask = null;
        }

        if (poll != null)
        {
            await poll.CancelAsync().ConfigureAwait(false);
            poll.Dispose();
        }

        if (pollTask != null)
        {
            try
            {
                await pollTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        Unsubscribe();
        SetState(LiveConnectionState.Disconnected);
    }

    /// <summary>Lets tests show Reconnecting without a socket.</summary>
    public void SimulateState(LiveConnectionState state) => SetState(state);

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var readings = await _api.GetCurrentReadingsAsync(cancellationToken).ConfigureAwait(false);
                ReadingsReceived?.Invoke(this, readings);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Subscribe()
    {
        lock (_gate)
        {
            if (_subscribed)
                return;
            _api.ActuatorChanged += OnActuator;
            _api.AlarmChanged += OnAlarm;
            _api.TimeChanged += OnTime;
            _subscribed = true;
        }
    }

    private void Unsubscribe()
    {
        lock (_gate)
        {
            if (!_subscribed)
                return;
            _api.ActuatorChanged -= OnActuator;
            _api.AlarmChanged -= OnAlarm;
            _api.TimeChanged -= OnTime;
            _subscribed = false;
        }
    }

    private void OnActuator(object? sender, ActuatorState state) => ActuatorChanged?.Invoke(this, state);

    private void OnTime(object? sender, SystemTimeDto time) => TimeUpdated?.Invoke(this, time);

    private void OnAlarm(object? sender, Alarm alarm) => AlarmChanged?.Invoke(this, alarm);

    private void SetState(LiveConnectionState state)
    {
        lock (_gate)
        {
            if (_state == state)
                return;
            _state = state;
        }

        StateChanged?.Invoke(this, state);
    }
}
