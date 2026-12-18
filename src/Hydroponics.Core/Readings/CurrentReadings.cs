namespace Hydroponics.Core.Readings;

public sealed class CurrentReadings
{
    public DateTimeOffset Timestamp { get; init; }

    public List<MetricReading> Metrics { get; init; } = [];
}
