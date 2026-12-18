namespace Hydroponics.Core.Actuation;

public enum ActuatorMode
{
    /// <summary>Steady off. No timer is running.</summary>
    Off = 0,

    /// <summary>Steady on. No timer is running.</summary>
    On = 1,

    /// <summary>Forced on or off until <see cref="ActuatorState.ManualOverrideExpiresAt"/>.</summary>
    ManualOverride = 2,

    /// <summary>One-shot "on for N minutes", then off.</summary>
    TimedRun = 3,

    /// <summary>Repeating on/off cycle until cancelled.</summary>
    RecurringCycle = 4
}
