namespace Hydroponics.Core.Readings;

public sealed class HistoryPoint
{
    public DateTimeOffset BucketStart { get; init; }

    public double? Value { get; init; }

    public ReadingQuality Quality { get; init; }
}

/// <summary>
/// Hourly buckets. <see cref="Bucket"/> is "hour" in this draft of the contract.
/// </summary>
public sealed class MetricHistory
{
    public MetricId Metric { get; init; }

    public string Unit { get; init; } = "";

    public string Bucket { get; init; } = "hour";

    public List<HistoryPoint> Points { get; init; } = [];
}
