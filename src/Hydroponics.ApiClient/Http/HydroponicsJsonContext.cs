using System.Text.Json;
using System.Text.Json.Serialization;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;

namespace Hydroponics.ApiClient.Http;

/// <summary>
/// Writes one enum as camelCase (<c>noData</c>, <c>timedRun</c>, <c>sunday</c>) and reads it
/// case-insensitively. The generic converter is the trim-safe form. Integers are rejected.
/// </summary>
public sealed class CamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public CamelCaseEnumConverter()
        : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    {
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    Converters =
    [
        typeof(CamelCaseEnumConverter<MetricId>),
        typeof(CamelCaseEnumConverter<ReadingQuality>),
        typeof(CamelCaseEnumConverter<ActuatorId>),
        typeof(CamelCaseEnumConverter<ActuatorMode>),
        typeof(CamelCaseEnumConverter<SchedulePattern>),
        typeof(CamelCaseEnumConverter<DayOfWeek>),
        typeof(CamelCaseEnumConverter<AlarmSeverity>),
        typeof(CamelCaseEnumConverter<DeviceRole>)
    ],
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(DashboardResponse))]
[JsonSerializable(typeof(List<MetricInventoryDto>))]
[JsonSerializable(typeof(ProfileDocument))]
[JsonSerializable(typeof(SetpointWriteRequest))]
[JsonSerializable(typeof(CalibrationWizardDto))]
[JsonSerializable(typeof(CalibrationSessionDto))]
[JsonSerializable(typeof(CalibrationSessionStartRequest))]
[JsonSerializable(typeof(DosingStatusDto))]
[JsonSerializable(typeof(List<CalibrationRecordDto>))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
[JsonSerializable(typeof(HistoryResponse))]
[JsonSerializable(typeof(HistorySummary))]
[JsonSerializable(typeof(OverrideRequest))]
[JsonSerializable(typeof(ActuatorCommandRequest))]
[JsonSerializable(typeof(List<ReadingDto>))]
[JsonSerializable(typeof(List<TimerDto>))]
[JsonSerializable(typeof(List<LatchDto>))]
[JsonSerializable(typeof(RestartRecordDto))]
[JsonSerializable(typeof(ActuatorDto))]
[JsonSerializable(typeof(AlertDto))]
[JsonSerializable(typeof(List<AlertDto>))]
[JsonSerializable(typeof(DeviceStatusDto))]
[JsonSerializable(typeof(SystemStatusDto))]
[JsonSerializable(typeof(SystemTimeDto))]
[JsonSerializable(typeof(UpdateSystemTimeRequest))]
[JsonSerializable(typeof(CurrentReadings))]
[JsonSerializable(typeof(MetricReading))]
[JsonSerializable(typeof(MetricHistory))]
[JsonSerializable(typeof(HistoryPoint))]
[JsonSerializable(typeof(List<ActuatorState>))]
[JsonSerializable(typeof(ActuatorState))]
[JsonSerializable(typeof(List<Schedule>))]
[JsonSerializable(typeof(Schedule))]
[JsonSerializable(typeof(List<Alarm>))]
[JsonSerializable(typeof(Alarm))]
[JsonSerializable(typeof(GrowProfileCatalog))]
[JsonSerializable(typeof(GrowStageProfile))]
[JsonSerializable(typeof(StageParameterSetpoint))]
[JsonSerializable(typeof(ActiveGrowStage))]
[JsonSerializable(typeof(DeviceHealthReport))]
[JsonSerializable(typeof(DeviceNodeHealth))]
[JsonSerializable(typeof(ActuatorCommandBody))]
[JsonSerializable(typeof(PowerCommand))]
[JsonSerializable(typeof(ManualOverrideCommand))]
[JsonSerializable(typeof(TimedRunCommand))]
[JsonSerializable(typeof(CycleCommand))]
[JsonSerializable(typeof(ExtendTimerCommand))]
[JsonSerializable(typeof(SetActiveStageCommand))]
[JsonSerializable(typeof(CameraConfigDto))]
[JsonSerializable(typeof(CameraStillDto))]
public partial class HydroponicsJsonContext : JsonSerializerContext
{
}
