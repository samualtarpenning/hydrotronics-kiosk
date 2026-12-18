using System.Reflection;
using System.Text.Json;

namespace Hydroponics.Core.Grow;

/// <summary>
/// Reads the research stage-profiles document (schema 1.0) into the normalized catalog
/// the API serves. The embedded file is the copy shipped with the app; numbers marked
/// "engineering judgment" are defaults to tune on site, not measured facts.
/// </summary>
public static class StageProfileLoader
{
    public const string EmbeddedResourceName = "Hydroponics.Core.Data.stage-profiles.json";

    public static GrowProfileCatalog LoadEmbedded()
    {
        var assembly = typeof(StageProfileLoader).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"Embedded grow-stage seed '{EmbeddedResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static GrowProfileCatalog Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var parameters = ReadParameterMetadata(root);
        var dynamics = ReadAlarmDynamics(root);

        var stages = new List<GrowStageProfile>();
        if (root.TryGetProperty("stages", out var stagesElement))
        {
            foreach (var stage in stagesElement.EnumerateObject())
            {
                stages.Add(new GrowStageProfile
                {
                    Id = stage.Name,
                    Name = ReadString(stage.Value, "name") ?? stage.Name,
                    Description = ReadString(stage.Value, "description") ?? "",
                    Parameters = ReadSetpoints(stage.Value, "parameters", parameters, dynamics)
                });
            }
        }

        return new GrowProfileCatalog
        {
            SchemaVersion = ReadString(root, "schema_version") ?? "",
            Title = ReadString(root, "title") ?? "",
            Generated = ReadString(root, "generated"),
            Crop = ReadString(root, "crop"),
            Systems = ReadStringList(root, "systems"),
            Stages = stages,
            StageIndependent = ReadSetpoints(root, "stage_independent", parameters, dynamics)
        };
    }

    private static List<StageParameterSetpoint> ReadSetpoints(
        JsonElement parent,
        string property,
        IReadOnlyDictionary<string, ParameterMeta> parameters,
        IReadOnlyDictionary<string, AlarmDynamic> dynamics)
    {
        var list = new List<StageParameterSetpoint>();
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Object)
            return list;

        foreach (var item in element.EnumerateObject())
        {
            if (item.Name.StartsWith('_'))
                continue;

            parameters.TryGetValue(item.Name, out var meta);
            dynamics.TryGetValue(item.Name, out var dynamic);
            var value = item.Value;
            var (rangeLow, rangeHigh) = ReadPair(value, "range");
            var (warnLow, warnHigh) = ReadBounds(value, "warning");
            var (critLow, critHigh) = ReadBounds(value, "critical");

            list.Add(new StageParameterSetpoint
            {
                Id = item.Name,
                Label = meta?.Label,
                Unit = meta?.Unit ?? dynamic?.Unit,
                Sensor = meta?.Sensor,
                Target = ReadNullableDouble(value, "target"),
                RangeLow = rangeLow,
                RangeHigh = rangeHigh,
                WarningLow = warnLow,
                WarningHigh = warnHigh,
                CriticalLow = critLow,
                CriticalHigh = critHigh,
                Basis = ReadString(value, "basis") ?? "",
                Notes = ReadString(value, "notes"),
                Sources = ReadStringList(value, "sources"),
                Hysteresis = dynamic?.Hysteresis,
                PersistenceSeconds = dynamic?.PersistenceSeconds,
                CriticalPersistenceSeconds = dynamic?.CriticalPersistenceSeconds
            });
        }

        return list;
    }

    private static Dictionary<string, ParameterMeta> ReadParameterMetadata(JsonElement root)
    {
        var map = new Dictionary<string, ParameterMeta>(StringComparer.Ordinal);
        if (!root.TryGetProperty("parameters", out var element) || element.ValueKind != JsonValueKind.Object)
            return map;

        foreach (var item in element.EnumerateObject())
        {
            map[item.Name] = new ParameterMeta(
                ReadString(item.Value, "label"),
                ReadString(item.Value, "unit"),
                ReadString(item.Value, "sensor"));
        }

        return map;
    }

    private static Dictionary<string, AlarmDynamic> ReadAlarmDynamics(JsonElement root)
    {
        var map = new Dictionary<string, AlarmDynamic>(StringComparer.Ordinal);
        if (!root.TryGetProperty("alarm_dynamics", out var element) || element.ValueKind != JsonValueKind.Object)
            return map;

        foreach (var item in element.EnumerateObject())
        {
            if (item.Name.StartsWith('_') || item.Value.ValueKind != JsonValueKind.Object)
                continue;

            map[item.Name] = new AlarmDynamic(
                ReadNullableDouble(item.Value, "hysteresis"),
                ReadNullableInt(item.Value, "persistence_s"),
                ReadNullableInt(item.Value, "critical_persistence_s"),
                ReadString(item.Value, "unit"));
        }

        return map;
    }

    private static (double? Low, double? High) ReadPair(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Array || element.GetArrayLength() < 2)
            return (null, null);

        return (ReadArrayDouble(element, 0), ReadArrayDouble(element, 1));
    }

    private static (double? Low, double? High) ReadBounds(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Object)
            return (null, null);

        return (ReadNullableDouble(element, "low"), ReadNullableDouble(element, "high"));
    }

    private static double? ReadArrayDouble(JsonElement array, int index)
    {
        var element = array[index];
        return element.ValueKind == JsonValueKind.Number ? element.GetDouble() : null;
    }

    private static double? ReadNullableDouble(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Number)
            return null;
        return element.GetDouble();
    }

    private static int? ReadNullableInt(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Number)
            return null;
        return element.GetInt32();
    }

    private static string? ReadString(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.String)
            return null;
        return element.GetString();
    }

    private static List<string> ReadStringList(JsonElement parent, string property)
    {
        var list = new List<string>();
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } text)
                list.Add(text);
        }

        return list;
    }

    private sealed record ParameterMeta(string? Label, string? Unit, string? Sensor);

    private sealed record AlarmDynamic(double? Hysteresis, int? PersistenceSeconds, int? CriticalPersistenceSeconds, string? Unit);
}
