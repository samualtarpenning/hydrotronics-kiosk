namespace Hydroponics.Core.Actuation;

public sealed class ActuatorState
{
    public ActuatorId Id { get; init; }

    /// <summary>The relay is energized when this is true. There is no level between off and on.</summary>
    public bool IsOn { get; init; }

    public ActuatorMode Mode { get; init; }

    /// <summary>Power to restore when a manual override expires. Not changed by the override itself.</summary>
    public bool BaselineOn { get; init; }

    public DateTimeOffset? ManualOverrideExpiresAt { get; init; }

    public DateTimeOffset? TimedRunEndsAt { get; init; }

    public int? CycleOnSeconds { get; init; }

    public int? CycleOffSeconds { get; init; }

    public DateTimeOffset? CyclePhaseEndsAt { get; init; }

    /// <summary>True when the current recurring-cycle phase is the on phase.</summary>
    public bool? CyclePhaseIsOn { get; init; }
}
