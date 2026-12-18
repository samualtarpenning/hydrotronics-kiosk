namespace Hydroponics.Core.Readings;

/// <summary>
/// One metric at a point in time. Temperature values are degrees Celsius on the wire.
/// </summary>
public sealed class MetricReading
{
    public MetricId Metric { get; init; }

    public double? Value { get; init; }

    public string Unit { get; init; } = "";

    public ReadingQuality Quality { get; init; }

    /// <summary>False when the controller has no sensor for this metric. Independent of <see cref="Quality"/>.</summary>
    public bool Installed { get; init; } = true;

    public DateTimeOffset? SampledAt { get; init; }

    /// <summary>Original quality text from the backend, kept so a later warm-up or stale token is not lost.</summary>
    public string? SourceQuality { get; init; }
}
