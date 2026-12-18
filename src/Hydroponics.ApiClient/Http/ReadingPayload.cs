using System.Text.Json;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Readings;

namespace Hydroponics.ApiClient.Http;

/// <summary>
/// Reads GET /api/readings/current and the readings array on GET /api/dashboard.
/// The UI wrapper ({timestamp, metrics}) still parses. Each reading is
/// deviceId, metric, value, unit, recordedAt, quality (valid or sensorFault), derived.
/// Air quality responses use metric airQuality.
/// </summary>
public static class ReadingPayload
{
    public static CurrentReadings Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return new CurrentReadings();

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
            return FromElements(root, timestamp: null);

        try
        {
            var typed = JsonSerializer.Deserialize(body, HydroponicsJsonContext.Default.CurrentReadings);
            if (typed is not null)
                return typed;
        }
        catch (JsonException)
        {
            // quality "valid" / "sensorFault" and metric aliases are not the UI enum names.
        }

        if (root.ValueKind != JsonValueKind.Object)
            return new CurrentReadings();

        DateTimeOffset? timestamp = null;
        if (TryProperty(root, "timestamp", out var stamp) && stamp.ValueKind == JsonValueKind.String
            && stamp.TryGetDateTimeOffset(out var parsed))
            timestamp = parsed;

        if (TryProperty(root, "metrics", out var metrics) && metrics.ValueKind == JsonValueKind.Array)
            return FromElements(metrics, timestamp);
        if (TryProperty(root, "readings", out var readings) && readings.ValueKind == JsonValueKind.Array)
            return FromElements(readings, timestamp);
        if (TryProperty(root, "metric", out _))
            return FromElements(Single(root), timestamp);

        return new CurrentReadings { Timestamp = timestamp ?? default };
    }

    public static CurrentReadings FromReadings(IEnumerable<ReadingDto>? readings)
    {
        var metrics = new List<MetricReading>();
        foreach (var reading in readings ?? [])
        {
            if (ToMetric(reading) is MetricReading metric)
                metrics.Add(metric);
        }

        return new CurrentReadings { Metrics = metrics };
    }

    public static MetricReading? ToMetric(ReadingDto reading)
    {
        if (!TryMetric(reading.Metric, out var metric))
            return null;

        var sourceQuality = WarmQuality(reading.Quality, reading.Extra);
        var quality = QualityOf(sourceQuality, reading.Derived, reading.Value);
        if (metric == MetricId.AirQuality && reading.Value is < 0 or > 1023)
        {
            quality = ReadingQuality.Fault;
            sourceQuality = "sensorFault";
        }

        return new MetricReading
        {
            Metric = metric,
            Value = reading.Value,
            Unit = reading.Unit ?? "",
            Quality = quality,
            Installed = quality is not ReadingQuality.NotInstalled,
            SampledAt = reading.RecordedAt,
            SourceQuality = sourceQuality
        };
    }

    private static CurrentReadings FromElements(JsonElement array, DateTimeOffset? timestamp)
    {
        var metrics = new List<MetricReading>();
        DateTimeOffset? latest = timestamp;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;
            if (ToMetric(item) is not MetricReading metric)
                continue;
            metrics.Add(metric);
            if (metric.SampledAt is DateTimeOffset sampled && (latest is null || sampled > latest))
                latest = sampled;
        }

        return new CurrentReadings { Timestamp = latest ?? default, Metrics = metrics };
    }

    private static JsonElement Single(JsonElement root)
    {
        using var document = JsonDocument.Parse("[" + root.GetRawText() + "]");
        return document.RootElement.Clone();
    }

    private static MetricReading? ToMetric(JsonElement item)
    {
        var name = StringOf(item, "metric");
        if (!TryMetric(name, out var metric))
            return null;

        double? value = null;
        if (TryProperty(item, "value", out var raw) && raw.ValueKind == JsonValueKind.Number && raw.TryGetDouble(out var number))
            value = number;

        var derived = TryProperty(item, "derived", out var derivedElement) && derivedElement.ValueKind == JsonValueKind.True;
        var sourceQuality = WarmQuality(StringOf(item, "quality"), item);
        var quality = QualityOf(sourceQuality, derived, value);
        if (metric == MetricId.AirQuality && value is < 0 or > 1023)
        {
            quality = ReadingQuality.Fault;
            sourceQuality = "sensorFault";
        }
        var installed = quality is not ReadingQuality.NotInstalled;
        if (TryProperty(item, "installed", out var installedElement) && installedElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
            installed = installedElement.GetBoolean();

        DateTimeOffset? sampled = null;
        if (TryTime(item, "recordedAt", out var recorded) || TryTime(item, "sampledAt", out recorded))
            sampled = recorded;

        return new MetricReading
        {
            Metric = metric,
            Value = value,
            Unit = StringOf(item, "unit") ?? "",
            Quality = quality,
            Installed = installed,
            SampledAt = sampled,
            SourceQuality = sourceQuality
        };
    }

    private static bool TryMetric(string? name, out MetricId metric)
    {
        if (AirQualityReading.IsName(name))
        {
            metric = MetricId.AirQuality;
            return true;
        }

        return Enum.TryParse(name, ignoreCase: true, out metric);
    }

    private static string? WarmQuality(string? quality, Dictionary<string, JsonElement>? extra)
    {
        if (quality is not null && quality.Contains("warm", StringComparison.OrdinalIgnoreCase))
            return quality;
        if (extra is null)
            return quality;
        foreach (var pair in extra)
        {
            if (!IsWarmKey(pair.Key))
                continue;
            if (pair.Value.ValueKind == JsonValueKind.True)
                return "warmingUp";
            if (pair.Value.ValueKind == JsonValueKind.String && pair.Value.GetString() is string text
                && text.Contains("warm", StringComparison.OrdinalIgnoreCase))
                return text;
        }

        return quality;
    }

    private static string? WarmQuality(string? quality, JsonElement item)
    {
        if (quality is not null && quality.Contains("warm", StringComparison.OrdinalIgnoreCase))
            return quality;
        foreach (var property in item.EnumerateObject())
        {
            if (!IsWarmKey(property.Name))
                continue;
            if (property.Value.ValueKind == JsonValueKind.True)
                return "warmingUp";
            if (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is string text
                && text.Contains("warm", StringComparison.OrdinalIgnoreCase))
                return text;
        }

        return quality;
    }

    private static bool IsWarmKey(string name) =>
        name.Equals("warming", StringComparison.OrdinalIgnoreCase)
        || name.Equals("warmingUp", StringComparison.OrdinalIgnoreCase)
        || name.Equals("warming_up", StringComparison.OrdinalIgnoreCase)
        || name.Equals("airQualityWarmup", StringComparison.OrdinalIgnoreCase);

    private static ReadingQuality QualityOf(string? quality, bool derived, double? value)
    {
        var key = quality?.Trim().ToLowerInvariant().Replace("-", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
        if (key is "sensorfault" or "fault")
            return ReadingQuality.Fault;
        if (key is "notinstalled")
            return ReadingQuality.NotInstalled;
        if (key is "stale")
            return ReadingQuality.Stale;
        if (key is "nodata")
            return ReadingQuality.NoData;
        if (derived || key is "derived")
            return ReadingQuality.Derived;
        if (value is null)
            return ReadingQuality.NoData;
        return ReadingQuality.Ok;
    }

    private static bool TryTime(JsonElement item, string name, out DateTimeOffset value)
    {
        value = default;
        return TryProperty(item, name, out var element)
            && element.ValueKind == JsonValueKind.String
            && element.TryGetDateTimeOffset(out value);
    }

    private static string? StringOf(JsonElement item, string name) =>
        TryProperty(item, name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static bool TryProperty(JsonElement item, string name, out JsonElement value)
    {
        foreach (var property in item.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
