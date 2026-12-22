using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;

namespace Hydroponics.Core.Api;

/// <summary>
/// Controller client. Routes and payloads follow the UI API contract. There is no /api/v1 prefix.
/// Temperatures on the wire are Celsius, including profile units written as degC.
/// </summary>
public interface IHydroponicsApi
{
    Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MetricInventoryDto>> GetMetricsAsync(CancellationToken cancellationToken);

    Task<ProfileDocument> GetProfileAsync(CancellationToken cancellationToken);

    Task<ProfileDocument> SaveProfileSetpointsAsync(SetpointWriteRequest request, CancellationToken cancellationToken);

    Task<ProfileDocument> RestoreProfileDefaultsAsync(CancellationToken cancellationToken);

    Task<CalibrationWizardDto> GetCalibrationWizardAsync(CancellationToken cancellationToken);

    /// <summary>The in-progress calibration session, or null when none exists (HTTP 404).</summary>
    Task<CalibrationSessionDto?> GetCalibrationSessionAsync(CancellationToken cancellationToken);

    /// <summary>Start a session, or return the one already in progress without moving its step.</summary>
    Task<CalibrationSessionDto> StartCalibrationSessionAsync(CalibrationSessionStartRequest request, CancellationToken cancellationToken);

    Task<CalibrationSessionDto> AdvanceCalibrationSessionAsync(CancellationToken cancellationToken);

    Task<CalibrationSessionDto> SkipCalibrationSessionAsync(CancellationToken cancellationToken);

    Task<CalibrationSessionDto> CancelCalibrationSessionAsync(CancellationToken cancellationToken);

    Task<CalibrationSessionDto> FinishCalibrationSessionAsync(CancellationToken cancellationToken);

    Task<DosingStatusDto> GetDosingAsync(CancellationToken cancellationToken);

    /// <summary>Calibration records, newest first. An empty list means the probe has not been calibrated.</summary>
    Task<IReadOnlyList<CalibrationRecordDto>> GetCalibrationsAsync(CancellationToken cancellationToken);

    /// <summary>Manual override. Omit <c>durationSeconds</c> for 30 minutes, send 3600 for one hour, or <c>untilAuto</c> for Until Auto.</summary>
    Task SetOverrideAsync(Guid actuatorId, OverrideRequest request, CancellationToken cancellationToken);

    Task ClearOverrideAsync(Guid actuatorId, CancellationToken cancellationToken);

    Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken);

    /// <summary>Acknowledge every open alert in one request.</summary>
    Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken);

    /// <summary>Cleared and acknowledged alerts for the Alarms History tab.</summary>
    Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken);

    /// <summary>Trends. <paramref name="range"/> is 24h, 7d, or 30d.</summary>
    Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken);

    Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken);

    Task<CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken);

    /// <summary>History. <paramref name="bucket"/> is <c>hour</c> or <c>raw</c>. Buckets are half-open [from, to).</summary>
    Task<MetricHistory> GetHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        string bucket,
        CancellationToken cancellationToken);

    /// <summary>Hourly history. Buckets are hour-aligned and half-open [from, to).</summary>
    Task<MetricHistory> GetHourlyHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken);

    /// <summary>Steady on/off. Clears any override, timed run, or cycle and becomes the new baseline.</summary>
    Task<ActuatorState> SetPowerAsync(ActuatorId id, bool on, CancellationToken cancellationToken);

    /// <summary>Force on or off until the expiry, then restore the baseline power.</summary>
    Task<ActuatorState> SetManualOverrideAsync(
        ActuatorId id,
        bool on,
        TimeSpan expiresIn,
        CancellationToken cancellationToken);

    /// <summary>One-shot: turn on for the duration, then turn off.</summary>
    Task<ActuatorState> StartTimedRunAsync(ActuatorId id, TimeSpan duration, CancellationToken cancellationToken);

    /// <summary>Repeat on for <paramref name="onDuration"/>, off for <paramref name="offDuration"/>, until cancelled.</summary>
    Task<ActuatorState> SetRecurringCycleAsync(
        ActuatorId id,
        TimeSpan onDuration,
        TimeSpan offDuration,
        CancellationToken cancellationToken);

    /// <summary>
    /// Cancel a manual override (restore baseline), a timed run (turn off), or a cycle (turn off).
    /// </summary>
    Task<ActuatorState> CancelTimerAsync(ActuatorId id, CancellationToken cancellationToken);

    /// <summary>Add time to the active override, timed run, or current cycle phase.</summary>
    Task<ActuatorState> ExtendTimerAsync(ActuatorId id, TimeSpan additional, CancellationToken cancellationToken);

    Task<IReadOnlyList<Schedule>> GetSchedulesAsync(CancellationToken cancellationToken);

    Task<Schedule> UpsertScheduleAsync(Schedule schedule, CancellationToken cancellationToken);

    Task DeleteScheduleAsync(string id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken);

    Task<Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken);

    Task<GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken);

    Task<ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken);

    Task<ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken);

    Task<DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken);

    /// <summary><c>GET /api/system/time</c>.</summary>
    Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken);

    /// <summary><c>PUT /api/system/time</c>. Returns the updated clock. Invalid zone or utcTime is HTTP 400.</summary>
    Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken);

    /// <summary><c>GET /api/camera/config</c>.</summary>
    Task<CameraConfigDto> GetCameraConfigAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CameraConfigDto { Enabled = false, ProxyStreamUrl = "/api/camera/stream" });

    /// <summary><c>POST /api/camera/snapshot</c>. Captures one still now.</summary>
    Task<CameraStillDto> CaptureCameraSnapshotAsync(CancellationToken cancellationToken) =>
        Task.FromException<CameraStillDto>(new NotSupportedException("Camera snapshot is not available."));
}
