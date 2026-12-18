using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Readings;

namespace Hydroponics.Core.Api;

/// <summary>
/// Live updates from the SignalR hub, or from the mock when no backend is configured.
/// <see cref="State"/> is what the shell status bar shows.
/// </summary>
public interface ILiveConnection
{
    LiveConnectionState State { get; }

    event EventHandler<LiveConnectionState>? StateChanged;

    event EventHandler<CurrentReadings>? ReadingsReceived;

    event EventHandler<ActuatorState>? ActuatorChanged;

    /// <summary>Hub event <c>ActuatorStateChanged</c>. Includes <c>cycle</c> when the backend sends it.</summary>
    event EventHandler<ActuatorDto>? ActuatorStateChanged;

    event EventHandler<Alarm>? AlarmChanged;

    event EventHandler<DeviceHealthReport>? HealthChanged;

    event EventHandler<SystemStatusDto>? SystemStatusReceived;

    event EventHandler? TimersUpdated;

    /// <summary>Hub event <c>LatchesUpdated</c>. Payload is a latch list.</summary>
    event EventHandler<IReadOnlyList<LatchDto>>? LatchesUpdated;

    /// <summary>Hub event <c>RestartRecorded</c>. Payload is one restart-log row.</summary>
    event EventHandler<RestartRecordDto>? RestartRecorded;

    /// <summary>
    /// Hub event <c>TimeUpdated</c>. The hub sends it to the caller on connect and broadcasts it
    /// after a successful <c>PUT /api/system/time</c>.
    /// </summary>
    event EventHandler<SystemTimeDto>? TimeUpdated;

    Task StartAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}
