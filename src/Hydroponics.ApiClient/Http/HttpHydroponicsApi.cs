using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;

namespace Hydroponics.ApiClient.Http;

public sealed class HttpHydroponicsApi : IHydroponicsApi
{
    private readonly HttpClient _http;

    public HttpHydroponicsApi(HttpClient http)
    {
        _http = http;
        if (!_http.DefaultRequestHeaders.Contains("X-Api-Contract"))
            _http.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Contract", ApiRoutes.ContractVersion);
    }

    public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.Dashboard, HydroponicsJsonContext.Default.DashboardResponse, cancellationToken);

    public async Task<IReadOnlyList<MetricInventoryDto>> GetMetricsAsync(CancellationToken cancellationToken) =>
        await GetAsync(ApiRoutes.Metrics, HydroponicsJsonContext.Default.ListMetricInventoryDto, cancellationToken);

    public Task<ProfileDocument> GetProfileAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.Profile, HydroponicsJsonContext.Default.ProfileDocument, cancellationToken);

    public Task<ProfileDocument> SaveProfileSetpointsAsync(SetpointWriteRequest request, CancellationToken cancellationToken) =>
        PutAsync(
            ApiRoutes.ProfileSetpoints,
            request,
            HydroponicsJsonContext.Default.SetpointWriteRequest,
            HydroponicsJsonContext.Default.ProfileDocument,
            cancellationToken);

    public Task<ProfileDocument> RestoreProfileDefaultsAsync(CancellationToken cancellationToken) =>
        SendAsync<object, ProfileDocument>(
            HttpMethod.Post,
            ApiRoutes.ProfileRestore,
            null,
            null,
            HydroponicsJsonContext.Default.ProfileDocument,
            cancellationToken);

    public Task<CalibrationWizardDto> GetCalibrationWizardAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.CalibrationWizard, HydroponicsJsonContext.Default.CalibrationWizardDto, cancellationToken);

    public async Task<CalibrationSessionDto?> GetCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync(ApiRoutes.CalibrationSession, HydroponicsJsonContext.Default.CalibrationSessionDto, cancellationToken).ConfigureAwait(false);
        }
        catch (HydroponicsNotFoundException)
        {
            return null;
        }
    }

    public Task<CalibrationSessionDto> StartCalibrationSessionAsync(CalibrationSessionStartRequest request, CancellationToken cancellationToken) =>
        PostAsync(
            ApiRoutes.CalibrationSession,
            request,
            HydroponicsJsonContext.Default.CalibrationSessionStartRequest,
            HydroponicsJsonContext.Default.CalibrationSessionDto,
            cancellationToken);

    public Task<CalibrationSessionDto> AdvanceCalibrationSessionAsync(CancellationToken cancellationToken) =>
        PostSession(ApiRoutes.CalibrationSessionAdvance, cancellationToken);

    public Task<CalibrationSessionDto> SkipCalibrationSessionAsync(CancellationToken cancellationToken) =>
        PostSession(ApiRoutes.CalibrationSessionSkip, cancellationToken);

    public Task<CalibrationSessionDto> CancelCalibrationSessionAsync(CancellationToken cancellationToken) =>
        PostSession(ApiRoutes.CalibrationSessionCancel, cancellationToken);

    public Task<CalibrationSessionDto> FinishCalibrationSessionAsync(CancellationToken cancellationToken) =>
        PostSession(ApiRoutes.CalibrationSessionFinish, cancellationToken);

    public Task<DosingStatusDto> GetDosingAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.Dosing, HydroponicsJsonContext.Default.DosingStatusDto, cancellationToken);

    public async Task<IReadOnlyList<CalibrationRecordDto>> GetCalibrationsAsync(CancellationToken cancellationToken) =>
        await GetAsync(ApiRoutes.Calibrations, HydroponicsJsonContext.Default.ListCalibrationRecordDto, cancellationToken);

    public Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken)
    {
        var path = $"{ApiRoutes.History}?metric={Uri.EscapeDataString(metric)}&range={Uri.EscapeDataString(range)}";
        return GetAsync(path, HydroponicsJsonContext.Default.HistoryResponse, cancellationToken);
    }

    private Task<CalibrationSessionDto> PostSession(string path, CancellationToken cancellationToken) =>
        PostAsync<object, CalibrationSessionDto>(path, null, null, HydroponicsJsonContext.Default.CalibrationSessionDto, cancellationToken);

    public async Task SetOverrideAsync(Guid actuatorId, OverrideRequest request, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(
            HttpMethod.Post,
            ApiRoutes.ActuatorOverride(actuatorId.ToString("D")),
            request,
            HydroponicsJsonContext.Default.OverrideRequest,
            cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearOverrideAsync(Guid actuatorId, CancellationToken cancellationToken)
    {
        using var response = await _http.DeleteAsync(ApiRoutes.ActuatorOverride(actuatorId.ToString("D")), cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync(ApiRoutes.AcknowledgeAlert(id.ToString(System.Globalization.CultureInfo.InvariantCulture)), null, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync(ApiRoutes.AcknowledgeAllAlerts, null, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync($"{ApiRoutes.Alerts}?includeCleared=true", HydroponicsJsonContext.Default.ListAlertDto, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            var alarms = await GetAlarmsAsync(includeCleared: true, cancellationToken).ConfigureAwait(false);
            return alarms.Select(alarm => new AlertDto
            {
                Id = long.TryParse(alarm.Id, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0,
                Severity = alarm.Severity == AlarmSeverity.Critical ? "critical" : "warning",
                Category = "crop",
                Message = alarm.Message,
                Title = alarm.Message,
                Value = alarm.ObservedValue,
                CreatedAt = alarm.RaisedAt,
                AcknowledgedAt = alarm.AcknowledgedAt,
                ClearedAt = alarm.ClearedAt,
                Active = alarm.ClearedAt is null
            }).Where(alert => alert.Id != 0).ToList();
        }
    }

    public Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.SystemStatus, HydroponicsJsonContext.Default.SystemStatusDto, cancellationToken);

    public Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.SystemTime, HydroponicsJsonContext.Default.SystemTimeDto, cancellationToken);

    public Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken) =>
        PutAsync(
            ApiRoutes.SystemTime,
            request,
            HydroponicsJsonContext.Default.UpdateSystemTimeRequest,
            HydroponicsJsonContext.Default.SystemTimeDto,
            cancellationToken);

    public Task<CameraConfigDto> GetCameraConfigAsync(CancellationToken cancellationToken) =>
        GetAsync(ApiRoutes.CameraConfig, HydroponicsJsonContext.Default.CameraConfigDto, cancellationToken);

    public Task<CameraStillDto> CaptureCameraSnapshotAsync(CancellationToken cancellationToken) =>
        PostAsync<object, CameraStillDto>(
            ApiRoutes.CameraSnapshot,
            null,
            null,
            HydroponicsJsonContext.Default.CameraStillDto,
            cancellationToken);

    public async Task<CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(ApiRoutes.CurrentReadings, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var body = response.Content is null
            ? ""
            : await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ReadingPayload.Parse(body);
    }

    public Task<MetricHistory> GetHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        string bucket,
        CancellationToken cancellationToken)
    {
        var normalized = bucket is "raw" or "hour" ? bucket : "hour";
        var path = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{ApiRoutes.History}?metric={Slug(metric)}&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}&bucket={normalized}");
        return GetAsync(path, HydroponicsJsonContext.Default.MetricHistory, cancellationToken);
    }

    public Task<MetricHistory> GetHourlyHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        GetHistoryAsync(metric, from, to, "hour", cancellationToken);

    public async Task<IReadOnlyList<ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken) =>
        await GetAsync(ApiRoutes.Actuators, HydroponicsJsonContext.Default.ListActuatorState, cancellationToken);

    public Task<ActuatorState> SetPowerAsync(ActuatorId id, bool on, CancellationToken cancellationToken) =>
        PostAsync(
            ApiRoutes.ActuatorCommands(Slug(id)),
            new ActuatorCommandBody { Command = "setPower", On = on },
            HydroponicsJsonContext.Default.ActuatorCommandBody,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);

    public Task<ActuatorState> SetManualOverrideAsync(
        ActuatorId id,
        bool on,
        TimeSpan expiresIn,
        CancellationToken cancellationToken)
    {
        var seconds = ToWholeSeconds(expiresIn, nameof(expiresIn));
        var request = new OverrideRequest { On = on };
        if (seconds != 1800)
            request.DurationSeconds = seconds;
        return PostAsync(
            ApiRoutes.ActuatorOverride(Slug(id)),
            request,
            HydroponicsJsonContext.Default.OverrideRequest,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);
    }

    public Task<ActuatorState> StartTimedRunAsync(ActuatorId id, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (duration.TotalSeconds < 1 || duration.TotalSeconds > 86400)
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "A command runs from 1 second to 24 hours.");
        return PostAsync(
            ApiRoutes.ActuatorCommands(Slug(id)),
            new ActuatorCommandRequest { On = true, DurationSeconds = (int)duration.TotalSeconds, Reason = "timed-run" },
            HydroponicsJsonContext.Default.ActuatorCommandRequest,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);
    }

    public Task<ActuatorState> SetRecurringCycleAsync(
        ActuatorId id,
        TimeSpan onDuration,
        TimeSpan offDuration,
        CancellationToken cancellationToken)
    {
        return PostAsync(
            ApiRoutes.ActuatorCommands(Slug(id)),
            new ActuatorCommandBody
            {
                Command = "cycle",
                OnMinutes = ToWholeMinutes(onDuration, nameof(onDuration)),
                OffMinutes = ToWholeMinutes(offDuration, nameof(offDuration))
            },
            HydroponicsJsonContext.Default.ActuatorCommandBody,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);
    }

    public Task<ActuatorState> CancelTimerAsync(ActuatorId id, CancellationToken cancellationToken) =>
        SendAsync<object, ActuatorState>(
            HttpMethod.Delete,
            ApiRoutes.ActuatorTimer(Slug(id)),
            body: null,
            bodyType: null,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);

    public Task<ActuatorState> ExtendTimerAsync(ActuatorId id, TimeSpan additional, CancellationToken cancellationToken) =>
        PostAsync(
            ApiRoutes.ActuatorExtendTimer(Slug(id)),
            new ExtendTimerCommand { AdditionalMinutes = ToWholeMinutes(additional, nameof(additional)) },
            HydroponicsJsonContext.Default.ExtendTimerCommand,
            HydroponicsJsonContext.Default.ActuatorState,
            cancellationToken);

    public async Task<IReadOnlyList<Schedule>> GetSchedulesAsync(CancellationToken cancellationToken) =>
        await GetAsync(ApiRoutes.Schedules, HydroponicsJsonContext.Default.ListSchedule, cancellationToken);

    public Task<Schedule> UpsertScheduleAsync(Schedule schedule, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schedule.Id);
        return PutAsync(
            ApiRoutes.Schedule(schedule.Id),
            schedule,
            HydroponicsJsonContext.Default.Schedule,
            HydroponicsJsonContext.Default.Schedule,
            cancellationToken);
    }

    public async Task DeleteScheduleAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        using var response = await _http.DeleteAsync(ApiRoutes.Schedule(id), cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken)
    {
        var path = includeCleared ? $"{ApiRoutes.Alerts}?includeCleared=true" : ApiRoutes.Alerts;
        return await GetAsync(path, HydroponicsJsonContext.Default.ListAlarm, cancellationToken).ConfigureAwait(false);
    }

    public Task<Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return SendAsync<object, Alarm>(
            HttpMethod.Post,
            ApiRoutes.AcknowledgeAlert(id),
            body: null,
            bodyType: null,
            HydroponicsJsonContext.Default.Alarm,
            cancellationToken);
    }

    public Task<GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The confirmed route list has no profile endpoint yet. The editor reads the embedded seed.
        return Task.FromResult(StageProfileLoader.LoadEmbedded());
    }

    public Task<ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var catalog = StageProfileLoader.LoadEmbedded();
        var stage = catalog.Stages.First(item => item.Id == "fruiting");
        return Task.FromResult(new ActiveGrowStage { StageId = stage.Id, Stage = stage });
    }

    public Task<ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(stageId);
        var catalog = StageProfileLoader.LoadEmbedded();
        var stage = catalog.Stages.FirstOrDefault(item => item.Id == stageId)
            ?? throw new HydroponicsNotFoundException($"Grow stage '{stageId}' was not found.");
        return Task.FromResult(new ActiveGrowStage { StageId = stage.Id, Stage = stage });
    }

    public async Task<DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken)
    {
        var status = await GetSystemStatusAsync(cancellationToken).ConfigureAwait(false);
        return new DeviceHealthReport
        {
            Timestamp = DateTimeOffset.UtcNow,
            Nodes = (status.Devices ?? []).Select(device => new DeviceNodeHealth
            {
                Id = device.Id ?? "",
                Role = device.Role == "relay" ? DeviceRole.Relay : DeviceRole.Sensor,
                Online = device.Online == true,
                LastSeen = device.LastSeenUtc is null ? null : new DateTimeOffset(DateTime.SpecifyKind(device.LastSeenUtc.Value, DateTimeKind.Utc)),
                FirmwareVersion = device.FirmwareVersion,
                WifiRssiDbm = device.WifiSignalDbm
            }).ToList()
        };
    }

    private async Task<HttpResponseMessage> SendRawAsync<TBody>(
        HttpMethod method,
        string path,
        TBody? body,
        JsonTypeInfo<TBody>? bodyType,
        CancellationToken cancellationToken)
        where TBody : class
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null && bodyType is not null)
            request.Content = JsonContent.Create(body, bodyType);
        return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T> GetAsync<T>(string path, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(response, type, cancellationToken).ConfigureAwait(false);
    }

    private Task<TResponse> PostAsync<TBody, TResponse>(
        string path,
        TBody? body,
        JsonTypeInfo<TBody>? bodyType,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
        where TBody : class =>
        SendAsync(HttpMethod.Post, path, body, bodyType, responseType, cancellationToken);

    private Task<TResponse> PutAsync<TBody, TResponse>(
        string path,
        TBody body,
        JsonTypeInfo<TBody> bodyType,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
        where TBody : class =>
        SendAsync(HttpMethod.Put, path, body, bodyType, responseType, cancellationToken);

    private async Task<TResponse> SendAsync<TBody, TResponse>(
        HttpMethod method,
        string path,
        TBody? body,
        JsonTypeInfo<TBody>? bodyType,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken)
        where TBody : class
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null && bodyType is not null)
            request.Content = JsonContent.Create(body, bodyType);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(response, responseType, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var value = await response.Content.ReadFromJsonAsync(type, cancellationToken).ConfigureAwait(false);
        if (value is null)
            throw new HydroponicsApiException((int)response.StatusCode, null, $"Empty JSON body from {response.RequestMessage?.RequestUri}.");
        return value;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = response.Content is null
            ? null
            : await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var message = $"Request to {response.RequestMessage?.RequestUri} failed with {(int)response.StatusCode}.";
        throw response.StatusCode switch
        {
            HttpStatusCode.NotFound => new HydroponicsNotFoundException(message),
            HttpStatusCode.Conflict => new HydroponicsConflictException(message),
            _ => new HydroponicsApiException((int)response.StatusCode, body, message)
        };
    }

    private static int ToWholeMinutes(TimeSpan duration, string parameterName)
    {
        if (duration.TotalSeconds < 60 || duration.TotalSeconds % 60 != 0)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                duration,
                "The draft HTTP contract expresses timer lengths in whole minutes.");
        }

        var minutes = (int)duration.TotalMinutes;
        ActuatorCommandRules.RequirePositiveMinutes(minutes, parameterName);
        return minutes;
    }

    private static int ToWholeSeconds(TimeSpan duration, string parameterName)
    {
        if (duration.TotalSeconds < 1 || duration.TotalSeconds % 1 != 0)
            throw new ArgumentOutOfRangeException(parameterName, duration, "Override expiry must be a whole number of seconds.");

        var seconds = (int)duration.TotalSeconds;
        if (seconds > ActuatorCommandRules.MaxMinutes * 60)
            throw new ArgumentOutOfRangeException(parameterName, duration, "Override expiry is too long.");

        return seconds;
    }

    internal static string Slug(MetricId metric) =>
        metric == MetricId.AirQuality
            ? AirQualityReading.MetricName
            : JsonNamingPolicy.CamelCase.ConvertName(metric.ToString());

    internal static string Slug(ActuatorId actuator) => JsonNamingPolicy.CamelCase.ConvertName(actuator.ToString());
}
