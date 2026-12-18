using Hydroponics.Core.Actuation;

namespace Hydroponics.Core.Scheduling;

public enum SchedulePattern
{
    /// <summary>On between <see cref="Schedule.WindowStartLocal"/> and <see cref="Schedule.WindowEndLocal"/> on <see cref="Schedule.Days"/>.</summary>
    DailyWindow = 0,

    /// <summary>On for <see cref="Schedule.EventDurationMinutes"/> at each clock time in <see cref="Schedule.EventTimesLocal"/>.</summary>
    ClockEvents = 1
}

/// <summary>
/// A schedule the backend evaluates in local time. This draft does not define ramps:
/// lights are on/off, so a daily window is a hard edge.
/// </summary>
public sealed class Schedule
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public ActuatorId Actuator { get; init; }

    public bool Enabled { get; init; } = true;

    public SchedulePattern Pattern { get; init; }

    public TimeOnly? WindowStartLocal { get; init; }

    public TimeOnly? WindowEndLocal { get; init; }

    public List<TimeOnly> EventTimesLocal { get; init; } = [];

    public int? EventDurationMinutes { get; init; }

    public List<DayOfWeek> Days { get; init; } = [];
}
