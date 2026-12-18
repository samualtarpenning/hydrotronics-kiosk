namespace Hydroponics.Core.Alarms;

public enum AlarmSeverity
{
    Warning = 0,
    Critical = 1
}

public sealed class Alarm
{
    public required string Id { get; init; }

    public AlarmSeverity Severity { get; init; }

    /// <summary>Metric id, actuator id, or a device id. Free text so the backend can add sources.</summary>
    public required string Source { get; init; }

    public required string Message { get; init; }

    public double? ObservedValue { get; init; }

    public string? Threshold { get; init; }

    public DateTimeOffset RaisedAt { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public DateTimeOffset? ClearedAt { get; set; }
}
