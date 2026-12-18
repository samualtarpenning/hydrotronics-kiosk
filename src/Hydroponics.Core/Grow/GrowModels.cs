namespace Hydroponics.Core.Grow;

/// <summary>
/// One parameter inside a grow stage, normalized from stage-profiles.json.
/// Null bounds mean "no limit on that side". Basis is the research label
/// (source, source-adapted, derived, engineering judgment) and is not a control decision.
/// </summary>
public sealed class StageParameterSetpoint
{
    public required string Id { get; init; }

    public string? Label { get; init; }

    public string? Unit { get; init; }

    public string? Sensor { get; init; }

    public double? Target { get; init; }

    public double? RangeLow { get; init; }

    public double? RangeHigh { get; init; }

    public double? WarningLow { get; init; }

    public double? WarningHigh { get; init; }

    public double? CriticalLow { get; init; }

    public double? CriticalHigh { get; init; }

    public string Basis { get; init; } = "";

    public string? Notes { get; init; }

    public List<string> Sources { get; init; } = [];

    public double? Hysteresis { get; init; }

    public int? PersistenceSeconds { get; init; }

    public int? CriticalPersistenceSeconds { get; init; }
}

public sealed class GrowStageProfile
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Description { get; init; } = "";

    public List<StageParameterSetpoint> Parameters { get; init; } = [];
}

public sealed class GrowProfileCatalog
{
    public required string SchemaVersion { get; init; }

    public required string Title { get; init; }

    public string? Generated { get; init; }

    public string? Crop { get; init; }

    public List<string> Systems { get; init; } = [];

    public List<GrowStageProfile> Stages { get; init; } = [];

    public List<StageParameterSetpoint> StageIndependent { get; init; } = [];
}

public sealed class ActiveGrowStage
{
    public required string StageId { get; init; }

    public required GrowStageProfile Stage { get; init; }
}
