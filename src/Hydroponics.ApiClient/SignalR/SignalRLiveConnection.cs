using System.Text.Json;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Readings;
using Hydroponics.ApiClient.Http;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hydroponics.ApiClient.SignalR;

/// <summary>
/// SignalR client for <c>/hubs/live</c>. Reconnect delays never stop: 0s, 2s, 5s, 10s, then 30s.
/// If the hub still closes, the start loop runs again until the connection is back.
/// </summary>
public sealed class SignalRLiveConnection : ILiveConnection, IAsyncDisposable
{
    private readonly ILogger<SignalRLiveConnection> _logger;
    private readonly HubConnection _connection;
    private readonly object _gate = new();
    private CancellationTokenSource? _session;
    private Task? _run;
    private bool _stopping;
    private int _restarting;
    private LiveConnectionState _state = LiveConnectionState.Disconnected;

    public SignalRLiveConnection(IOptions<HydroponicsClientOptions> options, ILogger<SignalRLiveConnection> logger)
    {
        _logger = logger;
        var value = options.Value;
        var hubUri = BuildHubUri(value);

        _connection = new HubConnectionBuilder()
            .WithUrl(hubUri, http =>
            {
                if (!string.IsNullOrEmpty(value.ApiKey))
                    http.Headers["X-Api-Key"] = value.ApiKey;
                http.Headers["X-Api-Contract"] = ApiRoutes.ContractVersion;
            })
            .WithAutomaticReconnect(new LiveHubRetryPolicy())
            .AddJsonProtocol(protocol =>
            {
                protocol.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, HydroponicsJsonContext.Default);
                protocol.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                protocol.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
            })
            .Build();

        // Match the backend hub: 15s keep-alive and a 60s client timeout.
        // The SignalR default 30s server timeout drops an otherwise healthy connection.
        _connection.ServerTimeout = TimeSpan.FromSeconds(60);
        _connection.KeepAliveInterval = TimeSpan.FromSeconds(15);

        _connection.On<List<ReadingDto>>("ReadingsReceived", readings =>
            ReadingsReceived?.Invoke(this, MapReadings(readings)));
        // The payload is the full GET /api/actuators object, including cycle and timer.
        _connection.On<ActuatorDto>("ActuatorStateChanged", actuator =>
        {
            ActuatorStateChanged?.Invoke(this, actuator);
            if (MapActuator(actuator) is ActuatorState state)
                ActuatorChanged?.Invoke(this, state);
            TimersUpdated?.Invoke(this, EventArgs.Empty);
        });
        _connection.On<AlertDto>("AlertRaised", alert =>
        {
            if (MapAlert(alert) is Alarm alarm)
                AlarmChanged?.Invoke(this, alarm);
        });
        _connection.On<DeviceStatusDto>("DeviceStatusChanged", device =>
            HealthChanged?.Invoke(this, MapDevice(device)));
        _connection.On<SystemStatusDto>("SystemStatusUpdated", status => SystemStatusReceived?.Invoke(this, status));
        _connection.On<List<TimerDto>>("TimersUpdated", _ => TimersUpdated?.Invoke(this, EventArgs.Empty));
        _connection.On<List<LatchDto>>("LatchesUpdated", latches => LatchesUpdated?.Invoke(this, latches));
        _connection.On<RestartRecordDto>("RestartRecorded", row => RestartRecorded?.Invoke(this, row));
        _connection.On<SystemTimeDto>("TimeUpdated", RaiseTimeUpdated);

        _connection.Reconnecting += error =>
        {
            _logger.LogWarning(error, "Live hub reconnecting");
            SetState(LiveConnectionState.Reconnecting);
            return Task.CompletedTask;
        };
        _connection.Reconnected += connectionId =>
        {
            _logger.LogInformation("Live hub reconnected ({ConnectionId})", connectionId);
            SetState(LiveConnectionState.Connected);
            return Task.CompletedTask;
        };
        _connection.Closed += error =>
        {
            if (!_stopping)
            {
                _logger.LogWarning(error, "Live hub closed");
                SetState(LiveConnectionState.Reconnecting);
                RestartAfterClose();
            }

            return Task.CompletedTask;
        };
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

    public event EventHandler<Alarm>? AlarmChanged;

    public event EventHandler<DeviceHealthReport>? HealthChanged;

    public event EventHandler<SystemStatusDto>? SystemStatusReceived;

    public event EventHandler? TimersUpdated;

    public event EventHandler<IReadOnlyList<LatchDto>>? LatchesUpdated;

    public event EventHandler<RestartRecordDto>? RestartRecorded;

    public event EventHandler<SystemTimeDto>? TimeUpdated;

    internal void RaiseTimeUpdated(SystemTimeDto time) => TimeUpdated?.Invoke(this, time);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_run != null)
                return _run;

            _stopping = false;
            _session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _run = RunAsync(_session.Token);
            return _run;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Task? run;
        lock (_gate)
        {
            _stopping = true;
            _session?.Cancel();
            run = _run;
            _run = null;
        }

        if (run != null)
        {
            try
            {
                await run.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        try
        {
            await _connection.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogDebug(exception, "Stopping the live hub threw");
        }

        SetState(LiveConnectionState.Disconnected);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private void RestartAfterClose()
    {
        if (Interlocked.Exchange(ref _restarting, 1) == 1)
            return;

        lock (_gate)
        {
            if (_stopping || _session is null || _session.IsCancellationRequested)
            {
                Interlocked.Exchange(ref _restarting, 0);
                return;
            }

            if (_run is { IsCompleted: false })
            {
                Interlocked.Exchange(ref _restarting, 0);
                return;
            }

            var token = _session.Token;
            _run = RunRestartAsync(token);
        }
    }

    private async Task RunRestartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref _restarting, 0);
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var attempt = 0;
        while (!cancellationToken.IsCancellationRequested && !_stopping)
        {
            try
            {
                if (_connection.State == HubConnectionState.Connected)
                {
                    SetState(LiveConnectionState.Connected);
                    return;
                }

                SetState(LiveConnectionState.Connecting);
                await _connection.StartAsync(cancellationToken).ConfigureAwait(false);
                SetState(LiveConnectionState.Connected);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                SetState(LiveConnectionState.Disconnected);
                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Live hub connection failed; retrying");
                SetState(LiveConnectionState.Reconnecting);
                try
                {
                    await Task.Delay(LiveHubRetryPolicy.DelayForAttempt(attempt), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    SetState(LiveConnectionState.Disconnected);
                    return;
                }

                attempt++;
            }
        }
    }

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

    internal static Uri BuildHubUri(HydroponicsClientOptions options)
    {
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri))
            throw new InvalidOperationException($"Hydroponics:BaseUrl '{options.BaseUrl}' is not an absolute URI.");

        var path = string.IsNullOrWhiteSpace(options.HubPath) ? "/hubs/live" : options.HubPath;
        if (!path.StartsWith('/'))
            path = "/" + path;

        var builder = new UriBuilder(baseUri)
        {
            Path = path,
            Query = string.IsNullOrEmpty(options.ApiKey) ? "" : "apiKey=" + Uri.EscapeDataString(options.ApiKey)
        };
        return builder.Uri;
    }

    private static CurrentReadings MapReadings(IReadOnlyList<ReadingDto> readings)
    {
        var metrics = new List<MetricReading>();
        foreach (var reading in readings)
        {
            if (ReadingPayload.ToMetric(reading) is not MetricReading metric)
                continue;
            metrics.Add(metric);
        }

        return new CurrentReadings { Timestamp = DateTimeOffset.UtcNow, Metrics = metrics };
    }

    private static ActuatorState? MapActuator(ActuatorDto actuator)
    {
        var id = actuator.Kind switch
        {
            "light" => ActuatorId.Lights,
            "pump" => ActuatorId.Pump,
            "fan" => ActuatorId.Fan,
            "exhaust" => ActuatorId.Exhaust,
            _ => (ActuatorId?)null
        };
        if (id is null)
            return null;
        return new ActuatorState
        {
            Id = id.Value,
            IsOn = actuator.On,
            Mode = actuator.Mode == "manual" ? ActuatorMode.ManualOverride : actuator.On ? ActuatorMode.On : ActuatorMode.Off,
            ManualOverrideExpiresAt = actuator.Override?.EndsAt
        };
    }

    private static Alarm? MapAlert(AlertDto alert)
    {
        if (alert.Severity is not ("warning" or "critical"))
            return null;
        return new Alarm
        {
            Id = alert.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Severity = alert.Severity == "critical" ? AlarmSeverity.Critical : AlarmSeverity.Warning,
            Source = alert.Key ?? alert.Category,
            Message = alert.Title ?? alert.Message,
            ObservedValue = alert.Value,
            Threshold = alert.Threshold?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            RaisedAt = alert.CreatedAt,
            AcknowledgedAt = alert.AcknowledgedAt,
            ClearedAt = alert.ClearedAt
        };
    }

    private static DeviceHealthReport MapDevice(DeviceStatusDto device) => new()
    {
        Timestamp = device.LastSeenAt ?? DateTimeOffset.UtcNow,
        Nodes =
        [
            new DeviceNodeHealth
            {
                Id = device.NodeId ?? device.Id.ToString("D"),
                Role = device.Role == "relay" ? DeviceRole.Relay : DeviceRole.Sensor,
                Online = device.Online,
                LastSeen = device.LastSeenAt,
                FirmwareVersion = device.FirmwareVersion
            }
        ]
    };
}
