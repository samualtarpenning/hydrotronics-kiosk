using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hydroponics.Core.Contract;

/// <summary>
/// JSON shapes from the UI API contract. Temperatures are Celsius. <c>installed</c> is not a status.
/// </summary>
public sealed class DashboardResponse
{
    public DateTimeOffset GeneratedAt { get; set; }

    /// <summary>Server clock. Null when the backend is older than the v1.1.0 time contract.</summary>
    public SystemTimeDto? Time { get; set; }

    /// <summary>
    /// Backend semantic version from <c>GET /api/dashboard</c>, such as <c>v4.0.0</c> or <c>4.0.0+abc1234</c>.
    /// Absent on older backends. The screen shows it before the first <c>SystemStatusUpdated</c>.
    /// </summary>
    public string? ServerVersion { get; set; }
    public string? ActiveStage { get; set; }
    public string? DayPhase { get; set; }
    public string? TargetStage { get; set; }
    public string? DailyStatusRule { get; set; }
    public string? OverallStatus { get; set; }
    public string? OverallStatusText { get; set; }
    public string? Mode { get; set; }
    public string? ActiveStageName { get; set; }
    public string? StageShortName { get; set; }
    public DashboardBanner? Banner { get; set; }
    public DashboardStartup? Startup { get; set; }
    public List<DashboardMetricDto> Metrics { get; set; } = [];

    /// <summary>Live samples on GET /api/dashboard. Air quality arrives here as metric airQuality.</summary>
    public List<ReadingDto> Readings { get; set; } = [];

    public List<ActuatorDto> Actuators { get; set; } = [];
    public List<AlertDto> ActiveAlerts { get; set; } = [];
}

public sealed class DashboardBanner
{
    public string? Severity { get; set; }
    public string? Title { get; set; }
    public string? Detail { get; set; }
    public int MoreCount { get; set; }
    public long? AlertId { get; set; }
}

public sealed class DashboardStartup
{
    /// <summary>starting, held, or normal.</summary>
    public string? State { get; set; }
    public string? Title { get; set; }
    public string? Detail { get; set; }
    public string? HeldReason { get; set; }
}

public sealed class DashboardMetricDto
{
    public string Metric { get; set; } = "";
    public bool Installed { get; set; }
    public double? Value { get; set; }
    public string? Unit { get; set; }
    public string? DisplayUnit { get; set; }
    public string? Status { get; set; }
    public string? Direction { get; set; }
    public double? Target { get; set; }
    public double? RangeLow { get; set; }
    public double? RangeHigh { get; set; }
    public double? WarnLow { get; set; }
    public double? WarnHigh { get; set; }
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    public double? BandPosition { get; set; }
    public DateTimeOffset? RecordedAt { get; set; }

    /// <summary>Reading quality from the current source: valid or sensorFault. Omitted on the dashboard shape.</summary>
    public string? Quality { get; set; }

    public bool Derived { get; set; }

    /// <summary>
    /// Optional warm-up text if a later backend sends it. The current backend does not.
    /// A missing value alone is "No signal", not "Warming up".
    /// </summary>
    public string? Error { get; set; }

    /// <summary>Optional baseline in counts. Absent until the backend publishes a usual level.</summary>
    public double? Usual { get; set; }

    /// <summary>Optional near-band edges. Counts when they are large, otherwise percent of usual.</summary>
    public double? UsualLow { get; set; }

    public double? UsualHigh { get; set; }

    /// <summary>Optional classification: near, above, below, or learning.</summary>
    public string? Comparison { get; set; }

    /// <summary>Optional current reading as a percent of usual, where 100 is the usual level.</summary>
    public double? RelativePercent { get; set; }

    public bool? WarmingUp { get; set; }

    /// <summary>Optional. False means the usual level is not established yet.</summary>
    public bool? BaselineReady { get; set; }

    /// <summary>Optional 5-minute rolling median in counts. Used when the backend publishes smoothed air quality.</summary>
    public double? SmoothedValue { get; set; }

    /// <summary>Optional 24-hour median baseline in counts.</summary>
    public double? Baseline24h { get; set; }

    /// <summary>Optional current level as a percent of <see cref="Baseline24h"/>, where 100 is the usual level.</summary>
    public double? PercentOfBaseline { get; set; }

    /// <summary>Optional advisory: <c>Calibrating</c>, <c>Normal</c>, or <c>Elevated</c>.</summary>
    public string? AdvisoryState { get; set; }

    /// <summary>Unpublished aliases such as baseline or classification. Known properties still bind on their own.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    public string? ParameterKey { get; set; }
    public string? LightsOnParameterKey { get; set; }
    public double? LightsOnTarget { get; set; }
    public double? LightsOnRangeLow { get; set; }
    public double? LightsOnRangeHigh { get; set; }
    public List<DayStatusDto> Days { get; set; } = [];
}

public sealed class DayStatusDto
{
    public string Date { get; set; } = "";
    /// <summary>within, warning, critical, or noData.</summary>
    public string Status { get; set; } = "noData";
}

public sealed class ActuatorDto
{
    public Guid Id { get; set; }
    public Guid DeviceId { get; set; }
    /// <summary>light (or lights), pump, fan, or exhaust.</summary>
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public int RelayIndex { get; set; }
    public bool On { get; set; }
    public string? Source { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset? TurnedOnAt { get; set; }
    public int? MaxRunSeconds { get; set; }
    /// <summary>auto or manual.</summary>
    public string Mode { get; set; } = "auto";
    public bool Held { get; set; }
    public string? HeldReason { get; set; }
    public ActuatorOverrideDto? Override { get; set; }
    public ActuatorCycleDto? Cycle { get; set; }
    public TimerDto? Timer { get; set; }
}

public sealed class ActuatorOverrideDto
{
    public bool On { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public int? RemainingSeconds { get; set; }
    public bool UntilAuto { get; set; }
}

/// <summary><c>phase</c>, <c>remainingSeconds</c>, <c>nextChangeAt</c>. Present when the actuator has an enabled cycle.</summary>
public sealed class ActuatorCycleDto
{
    public string? Phase { get; set; }
    public int RemainingSeconds { get; set; }
    public DateTimeOffset? NextChangeAt { get; set; }
}

public sealed class TimerDto
{
    public string Kind { get; set; } = "";
    public Guid Id { get; set; }
    public Guid ActuatorId { get; set; }
    public string? ActuatorName { get; set; }
    public bool? DesiredOn { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public int? RemainingSeconds { get; set; }
    public string? Phase { get; set; }
    public int? PhaseRemainingSeconds { get; set; }
    public bool Enabled { get; set; }
    public bool UntilAuto { get; set; }
    public string? Reason { get; set; }
}

public sealed class AlertDto
{
    public long Id { get; set; }
    public string Severity { get; set; } = "";
    public string Category { get; set; } = "";
    public string? Key { get; set; }
    public string Message { get; set; } = "";
    public double? Value { get; set; }
    public double? Threshold { get; set; }
    public Guid? DeviceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset? ClearedAt { get; set; }
    public bool Active { get; set; }
    public string? Title { get; set; }
    public string? Detail { get; set; }
    public string? ParameterKey { get; set; }
    public string? Unit { get; set; }
    public string? Direction { get; set; }
    public string? Note { get; set; }
    public string? AcknowledgedBy { get; set; }
    public string? TargetText { get; set; }
    public string? Stage { get; set; }

    /// <summary>How long the alert has been active. The backend sends fractional seconds, whole seconds, or null.</summary>
    public double? DurationSeconds { get; set; }
}

public sealed class ReadingDto
{
    public Guid? DeviceId { get; set; }
    public string Metric { get; set; } = "";
    public double? Value { get; set; }
    public string? Unit { get; set; }
    public DateTimeOffset? RecordedAt { get; set; }
    /// <summary>valid or sensorFault.</summary>
    public string? Quality { get; set; }
    public bool Derived { get; set; }

    /// <summary>Later fields, such as a warm-up flag, stay available without breaking the reading.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class MetricInventoryDto
{
    public string Metric { get; set; } = "";
    public bool Installed { get; set; }
    public string? SensorId { get; set; }
    public string? NodeId { get; set; }
    public string? Unit { get; set; }
    public DateTimeOffset? LastValidAt { get; set; }
    public string? State { get; set; }
}

public sealed class HistoryResponse
{
    public string Metric { get; set; } = "";
    public string? Bucket { get; set; }
    public bool SensorInstalled { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Range { get; set; }
    public string? Day { get; set; }
    public HistorySummary? Summary { get; set; }
    public List<HistoryBand> Bands { get; set; } = [];
    public List<HistoryPointDto> Points { get; set; } = [];
    public List<ActuatorRunDto> ActuatorRuns { get; set; } = [];
}

public sealed class HistorySummary
{
    /// <summary>Latest valid raw reading. This is the live value, not the last bucket average.</summary>
    public double? Now { get; set; }

    /// <summary>Min and max across the requested window.</summary>
    public double? Min { get; set; }

    public double? Max { get; set; }

    /// <summary>Min of valid raw readings on the local calendar day. Null when that day has no reading.</summary>
    public double? TodayMin { get; set; }

    public double? TodayMax { get; set; }
    public double? Average { get; set; }
    public double TimeInTargetHours { get; set; }

    /// <summary>Window length in hours (<c>to</c> minus <c>from</c>). A 24 h range is 24.</summary>
    public double? TotalHours { get; set; }

    public double HoursOutOfRange { get; set; }

    /// <summary>Unpublished names such as minToday or spanHours. Known properties still bind on their own.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed class HistoryBand
{
    public DateTimeOffset FromUtc { get; set; }
    public DateTimeOffset ToUtc { get; set; }
    public string? Phase { get; set; }
    public double? RangeLow { get; set; }
    public double? RangeHigh { get; set; }
    public double? WarnLow { get; set; }
    public double? WarnHigh { get; set; }
}

public sealed class HistoryPointDto
{
    public DateTimeOffset Time { get; set; }
    public double? Value { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public double? Average { get; set; }
    public int? SampleCount { get; set; }
}

public sealed class ActuatorRunDto
{
    public Guid ActuatorId { get; set; }
    public string? ActuatorKind { get; set; }
    public DateTimeOffset OnFromUtc { get; set; }
    public DateTimeOffset ToUtc { get; set; }
}

public sealed class ProfileDocument
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ShortName { get; set; }
    public List<SetpointDto> Setpoints { get; set; } = [];
}

public sealed class SetpointDto
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>Profile file units use degC. Tile units use C. The UI converts both to °F.</summary>
    public string? Unit { get; set; }
    public string? SensorBinding { get; set; }
    public bool Active { get; set; } = true;
    public double? Target { get; set; }
    public double? RangeLow { get; set; }
    public double? RangeHigh { get; set; }
    public double? WarnLow { get; set; }
    public double? WarnHigh { get; set; }
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    public double? Hysteresis { get; set; }
    public int? PersistenceSeconds { get; set; }
    public int? CriticalPersistenceSeconds { get; set; }
    public string? Basis { get; set; }
    /// <summary>Source, Adapted, Derived, or EJ.</summary>
    public string? BasisBadge { get; set; }
    public string? Applies { get; set; }
    public string? AlarmWhenWarning { get; set; }
    public string? AlarmWhenCritical { get; set; }
    public string? LowSideAlarmActiveWhen { get; set; }
    public bool IsCustomized { get; set; }
    public string? Notes { get; set; }
    public List<string> Sources { get; set; } = [];
}

public sealed class SetpointWrite
{
    public string Key { get; set; } = "";
    public double? Target { get; set; }
    public double? RangeLow { get; set; }
    public double? RangeHigh { get; set; }
    public double? WarnLow { get; set; }
    public double? WarnHigh { get; set; }
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    public double? Hysteresis { get; set; }
    public int? PersistenceSeconds { get; set; }
    public int? CriticalPersistenceSeconds { get; set; }
}

public sealed class SetpointWriteRequest
{
    public List<SetpointWrite> Setpoints { get; set; } = [];
}

public sealed class CalibrationWizardDto
{
    public string Metric { get; set; } = "";
    public bool TemperatureCompensated { get; set; }
    public string? Note { get; set; }
    public List<CalibrationStepDto> Steps { get; set; } = [];
}

public sealed class CalibrationRecordDto
{
    public string? Id { get; set; }
    public string? SensorId { get; set; }
    public string? NodeId { get; set; }
    public string? Metric { get; set; }
    public string? Kind { get; set; }
    public string? PerformedBy { get; set; }
    public string? Result { get; set; }
    public string? Notes { get; set; }
    public string? PointsJson { get; set; }

    /// <summary><c>ok</c>, <c>dueSoon</c>, or <c>overdue</c>. <c>dueSoon</c> is still in the future and within 7 days.</summary>
    public string? DueState { get; set; }

    public DateTimeOffset? PerformedUtc { get; set; }
    public DateTimeOffset? NextDueUtc { get; set; }
}

public sealed class CalibrationStepDto
{
    public int Order { get; set; }
    public string Kind { get; set; } = "";
    public string? Name { get; set; }
    public double? Standard { get; set; }
    public bool Required { get; set; }
    public bool ClearsPrior { get; set; }
}

public sealed class CalibrationSessionDto
{
    public Guid Id { get; set; }
    public string Metric { get; set; } = "";
    public string? NodeId { get; set; }
    public string? SensorId { get; set; }

    /// <summary><c>inProgress</c>, <c>finished</c>, or <c>cancelled</c>.</summary>
    public string Status { get; set; } = "";

    public int Step { get; set; }
    public int StepCount { get; set; }
    public string? StepKind { get; set; }
    public string? StepName { get; set; }
    public double? Standard { get; set; }
    public bool CanCapture { get; set; }
    public bool CanSkip { get; set; }
    public bool HighSkipped { get; set; }
    public string? PerformedBy { get; set; }
    public DateTimeOffset? StartedUtc { get; set; }
    public DateTimeOffset? UpdatedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
    public bool DosingPaused { get; set; }
    public CalibrationStabilityDto? Stability { get; set; }
}

public sealed class CalibrationStabilityDto
{
    public bool Stable { get; set; }
    public bool ReadyToCapture { get; set; }
    public string? Label { get; set; }
    public double? Drift { get; set; }
    public string? DriftUnit { get; set; }
    public int? WindowSeconds { get; set; }
    public int? SampleCount { get; set; }
    public int? MinimumSamples { get; set; }
    public double? MaxDrift { get; set; }
    public string? Rule { get; set; }
}

public sealed class CalibrationSessionStartRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PerformedBy { get; set; }
}

public sealed class DosingStatusDto
{
    public bool Locked { get; set; }
    public string? LockReason { get; set; }
    public int StartedCount { get; set; }
    public int CompletedCount { get; set; }
    public int AbortedCount { get; set; }
    public DateTimeOffset? LockedUtc { get; set; }
    public bool CalibrationPaused { get; set; }
    public string? CalibrationPauseReason { get; set; }
    public DateTimeOffset? CalibrationPausedUtc { get; set; }
}

public sealed class LatchDto
{
    public string? Id { get; set; }
    public Guid? DeviceId { get; set; }
    public string? NodeId { get; set; }
    public string? CutoffId { get; set; }
    public string? State { get; set; }
    public bool InputActive { get; set; }
    public bool InputKnown { get; set; }
    public string? LastRefusalReason { get; set; }
    public DateTimeOffset? LatchedUtc { get; set; }
    public string? AckBy { get; set; }
    public DateTimeOffset? AckUtc { get; set; }
    public string? AckNote { get; set; }
    public DateTimeOffset? ClearedUtc { get; set; }
}

public sealed class RestartRecordDto
{
    public string? Reason { get; set; }
    public string? BootId { get; set; }
    public string? PreviousBootId { get; set; }
    public double? DowntimeSeconds { get; set; }
    public DateTimeOffset? RecordedUtc { get; set; }
}

public sealed class OverrideRequest
{
    public bool On { get; set; }

    /// <summary>Omitted for the 30 minute default. 3600 is one hour. Ignored when <see cref="UntilAuto"/> is true.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DurationSeconds { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UntilAuto { get; set; }
}

public sealed class DeviceStatusDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>sensor, relay, or combined.</summary>
    public string? Role { get; set; }
    public string? NodeId { get; set; }
    public string? Host { get; set; }
    public string? Status { get; set; }
    public bool Online { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    public string? FirmwareVersion { get; set; }
}

public sealed class ActuatorCommandRequest
{
    public bool On { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DurationSeconds { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; set; }
}

public static class ContractMetrics
{
    public static readonly string[] NotInstalled =
    [
        "ec", "co2", "solutionTemperature", "reservoirLevel", "dissolvedOxygen", "dli"
    ];

    public static bool IsTemperature(string? metric, string? unit) =>
        metric is "temperature" or "solutionTemperature"
        || unit is "C" or "degC";
}

/// <summary><c>GET /api/camera/config</c>.</summary>
public sealed class CameraConfigDto
{
    public bool Enabled { get; set; }
    public string? LocalStreamUrl { get; set; }
    public string? ProxyStreamUrl { get; set; }
    public List<string> CaptureLocalTimes { get; set; } = [];
    public DateTimeOffset? LastCapturedAtUtc { get; set; }
    public int TotalStills { get; set; }
}

/// <summary>Returned by <c>POST /api/camera/snapshot</c> and SignalR <c>CameraStillCaptured</c>.</summary>
public sealed class CameraStillDto
{
    public long Id { get; set; }
    public DateTimeOffset CapturedAtUtc { get; set; }
    public string Slot { get; set; } = "manual";
    public string? ImageUrl { get; set; }
    public long SizeBytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double? TempC { get; set; }
    public double? HumidityPct { get; set; }
    public double? VpdKpa { get; set; }
    public double? Ph { get; set; }
}
