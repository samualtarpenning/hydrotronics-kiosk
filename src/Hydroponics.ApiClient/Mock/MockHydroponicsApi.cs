using System.Globalization;
using Hydroponics.ApiClient.Camera;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Alarms;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Grow;
using Hydroponics.Core.Readings;
using Hydroponics.Core.Scheduling;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;

namespace Hydroponics.ApiClient.Mock;

/// <summary>
/// In-memory backend used when <c>Hydroponics:UseMock</c> is true. Grow stages are seeded from
/// the embedded stage-profiles document. Actuator timers follow <see cref="IClock"/>.
/// </summary>
public class MockHydroponicsApi : IHydroponicsApi
{
    private readonly IClock _clock;
    private readonly GrowProfileCatalog _catalog;
    private readonly object _gate = new();
    private readonly Dictionary<ActuatorId, ActuatorRuntime> _actuators = [];
    private readonly Dictionary<string, Schedule> _schedules = new(StringComparer.Ordinal);
    private readonly List<Alarm> _alarms = [];
    private readonly Dictionary<Guid, OverrideRequest> _overrides = [];
    private readonly Dictionary<long, DateTimeOffset> _acknowledgedAlerts = [];
    private readonly List<CalibrationRecordDto> _calibrations = [];
    private CalibrationSessionDto? _session;
    private ProfileDocument? _profile;
    private string _activeStageId;
    private string _timeZoneId = DisplayTime.DefaultTimeZoneId;
    private bool _ntpEnabled = true;
    private bool _ntpSynced = true;
    private DateTimeOffset _manualUtc;
    private DateTimeOffset _manualAnchor;

    /// <summary>home, startup, or held. The screen session uses this so headless shots can show each controls state.</summary>
    public string DashboardMode { get; set; } = "home";

    /// <summary>Clears acknowledgements so a later headless render starts from the designed alarm list.</summary>
    public void ResetAcknowledgements()
    {
        lock (_gate)
            _acknowledgedAlerts.Clear();
    }

    public MockHydroponicsApi()
        : this(new SystemClock(), StageProfileLoader.LoadEmbedded())
    {
    }

    public MockHydroponicsApi(IClock clock, GrowProfileCatalog? catalog = null)
    {
        _clock = clock;
        _catalog = catalog ?? StageProfileLoader.LoadEmbedded();
        if (_catalog.Stages.Count == 0)
            throw new InvalidOperationException("The grow-stage catalog has no stages.");

        _activeStageId = _catalog.Stages.Any(stage => stage.Id == "fruiting")
            ? "fruiting"
            : _catalog.Stages[0].Id;

        foreach (var id in Enum.GetValues<ActuatorId>())
            _actuators[id] = new ActuatorRuntime(id);

        SeedSchedules();
    }

    public event EventHandler<ActuatorState>? ActuatorChanged;

    public event EventHandler<Alarm>? AlarmChanged;

    /// <summary>Raised after <see cref="UpdateSystemTimeAsync"/> applies a change.</summary>
    public event EventHandler<SystemTimeDto>? TimeChanged;

    public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dash = DashboardMode switch
        {
            "startup" => DesignDashboard.Startup(_clock.UtcNow),
            "held" => DesignDashboard.Held(_clock.UtcNow),
            _ => DesignDashboard.Home(_clock.UtcNow)
        };
        lock (_gate)
        {
            foreach (var actuator in dash.Actuators)
            {
                if (!_overrides.TryGetValue(actuator.Id, out var request))
                    continue;
                var until = request.UntilAuto == true;
                actuator.Mode = "manual";
                actuator.On = request.On;
                actuator.Override = new ActuatorOverrideDto
                {
                    On = request.On,
                    UntilAuto = until,
                    RemainingSeconds = until ? null : request.DurationSeconds ?? 1800,
                    EndsAt = until ? null : _clock.UtcNow.AddSeconds(request.DurationSeconds ?? 1800)
                };
            }

            foreach (var alert in dash.ActiveAlerts)
            {
                if (!_acknowledgedAlerts.TryGetValue(alert.Id, out var acknowledgedAt))
                    continue;
                alert.Active = true;
                alert.AcknowledgedAt = acknowledgedAt;
            }
        }

        dash.Time = SnapshotTime();
        return Task.FromResult(dash);
    }

    public Task<IReadOnlyList<MetricInventoryDto>> GetMetricsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dash = GetDashboardAsync(cancellationToken).GetAwaiter().GetResult();
        IReadOnlyList<MetricInventoryDto> metrics = dash.Metrics.Select(metric => new MetricInventoryDto
        {
            Metric = metric.Metric,
            Installed = metric.Installed,
            Unit = metric.Unit,
            State = metric.Installed ? metric.Status : "notInstalled",
            SensorId = metric.Installed && metric.Metric == "ph" ? "ezo-ph-01" : metric.Installed ? "dht11-01" : null,
            NodeId = metric.Installed && metric.Metric != "vpd" ? "climate-01" : null
        }).ToList();
        return Task.FromResult(metrics);
    }

    public Task<ProfileDocument> GetProfileAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult(Clone(_profile ??= BuildProfile()));
    }

    public Task<ProfileDocument> SaveProfileSetpointsAsync(SetpointWriteRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _profile ??= BuildProfile();
            foreach (var write in request.Setpoints)
            {
                var row = _profile.Setpoints.FirstOrDefault(item => item.Key == write.Key);
                if (row is null)
                    continue;
                row.Target = write.Target;
                row.RangeLow = write.RangeLow;
                row.RangeHigh = write.RangeHigh;
                row.WarnLow = write.WarnLow;
                row.WarnHigh = write.WarnHigh;
                row.CritLow = write.CritLow;
                row.CritHigh = write.CritHigh;
                row.Hysteresis = write.Hysteresis;
                row.PersistenceSeconds = write.PersistenceSeconds;
                row.CriticalPersistenceSeconds = write.CriticalPersistenceSeconds;
                row.IsCustomized = true;
                row.AlarmWhenWarning = AlarmRule(row.WarnLow, row.WarnHigh);
                row.AlarmWhenCritical = AlarmRule(row.CritLow, row.CritHigh);
            }

            return Task.FromResult(Clone(_profile));
        }
    }

    public Task<ProfileDocument> RestoreProfileDefaultsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _profile = BuildProfile();
            return Task.FromResult(Clone(_profile));
        }
    }

    public Task<CalibrationWizardDto> GetCalibrationWizardAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(DesignDashboard.Wizard());
    }

    public Task<CalibrationSessionDto?> GetCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult(_session is { Status: "inProgress" } session ? CopySession(session) : null);
    }

    public Task<CalibrationSessionDto> StartCalibrationSessionAsync(CalibrationSessionStartRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_session is { Status: "inProgress" })
                return Task.FromResult(CopySession(_session));

            var now = _clock.UtcNow;
            var session = new CalibrationSessionDto
            {
                Id = Guid.NewGuid(),
                Metric = "ph",
                NodeId = "climate-01",
                SensorId = "ezo-ph-01",
                Status = "inProgress",
                StepCount = WizardSteps.Length,
                PerformedBy = string.IsNullOrWhiteSpace(request.PerformedBy) ? null : request.PerformedBy,
                StartedUtc = now,
                DosingPaused = true,
                HighSkipped = false
            };
            Place(session, 1);
            _session = session;
            return Task.FromResult(CopySession(session));
        }
    }

    public Task<CalibrationSessionDto> AdvanceCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var session = RequireSession();
            var kind = session.StepKind;
            if (kind == "finish")
                throw new HydroponicsConflictException("The finish step is completed with POST /api/calibration-wizard/session/finish.");

            if (kind is "mid" or "low" or "high")
                _calibrations.Insert(0, LoggedPoint(session));

            Place(session, session.Step + 1);
            return Task.FromResult(CopySession(session));
        }
    }

    public Task<CalibrationSessionDto> SkipCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var session = RequireSession();
            if (session.StepKind != "high")
                throw new HydroponicsConflictException("Only the optional high point can be skipped.");

            session.HighSkipped = true;
            Place(session, session.Step + 1);
            return Task.FromResult(CopySession(session));
        }
    }

    public Task<CalibrationSessionDto> CancelCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var session = RequireSession();
            var now = _clock.UtcNow;
            session.Status = "cancelled";
            session.DosingPaused = false;
            session.FinishedUtc = now;
            session.UpdatedUtc = now;
            session.CanCapture = false;
            session.CanSkip = false;
            return Task.FromResult(CopySession(session));
        }
    }

    public Task<CalibrationSessionDto> FinishCalibrationSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var session = RequireSession();
            if (session.StepKind != "finish")
                throw new HydroponicsConflictException("Finish is only available on the last step.");

            var now = _clock.UtcNow;
            session.Status = "finished";
            session.DosingPaused = false;
            session.FinishedUtc = now;
            session.UpdatedUtc = now;
            session.CanCapture = false;
            session.CanSkip = false;
            return Task.FromResult(CopySession(session));
        }
    }

    public Task<DosingStatusDto> GetDosingAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var paused = _session is { Status: "inProgress", DosingPaused: true };
            return Task.FromResult(new DosingStatusDto
            {
                Locked = true,
                LockReason = "restart_until_probes_valid",
                StartedCount = 0,
                CompletedCount = 0,
                AbortedCount = 0,
                LockedUtc = _clock.UtcNow,
                CalibrationPaused = paused,
                CalibrationPauseReason = paused ? "calibration" : null,
                CalibrationPausedUtc = paused ? _session!.StartedUtc : null
            });
        }
    }

    public Task<IReadOnlyList<CalibrationRecordDto>> GetCalibrationsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult<IReadOnlyList<CalibrationRecordDto>>(_calibrations.Select(CopyRecord).ToList());
    }

    private CalibrationSessionDto RequireSession() =>
        _session is { Status: "inProgress" } session
            ? session
            : throw new HydroponicsNotFoundException("No calibration session is in progress.");

    private void Place(CalibrationSessionDto session, int step)
    {
        var definition = WizardSteps[step - 1];
        session.Step = step;
        session.StepKind = definition.Kind;
        session.StepName = definition.Name;
        session.Standard = definition.Standard;
        session.CanCapture = definition.Kind is "mid" or "low" or "high";
        session.CanSkip = definition.Kind == "high";
        session.UpdatedUtc = _clock.UtcNow;
        session.Stability = WaitingStability();
    }

    private CalibrationRecordDto LoggedPoint(CalibrationSessionDto session) => new()
    {
        Id = Guid.NewGuid().ToString("D"),
        SensorId = session.SensorId,
        NodeId = session.NodeId,
        Metric = "ph",
        Kind = session.StepKind,
        PerformedBy = session.PerformedBy,
        Result = "logged",
        Notes = "Logged the point. This server does not send a probe command.",
        PointsJson = session.Standard is double standard
            ? "{\"standard\":" + standard.ToString("0.##", CultureInfo.InvariantCulture) + "}"
            : null,
        DueState = "ok",
        PerformedUtc = _clock.UtcNow
    };

    private static CalibrationStabilityDto WaitingStability() => new()
    {
        Stable = false,
        ReadyToCapture = false,
        Label = "Waiting for readings",
        Drift = null,
        DriftUnit = "pH",
        WindowSeconds = 60,
        SampleCount = 0,
        MinimumSamples = 3,
        MaxDrift = 0.02,
        Rule = "Stable when at least 3 valid pH samples in the last 60 seconds differ by at most 0.02 pH. Drift is the max minus the min in that window."
    };

    private static readonly (string Kind, string Name, double? Standard)[] WizardSteps =
    [
        ("prepare", "Prepare", null),
        ("mid", "Mid 7.00", 7),
        ("low", "Low 4.00", 4),
        ("high", "High 10.00", 10),
        ("finish", "Finish", null)
    ];

    private static CalibrationSessionDto CopySession(CalibrationSessionDto session) => new()
    {
        Id = session.Id,
        Metric = session.Metric,
        NodeId = session.NodeId,
        SensorId = session.SensorId,
        Status = session.Status,
        Step = session.Step,
        StepCount = session.StepCount,
        StepKind = session.StepKind,
        StepName = session.StepName,
        Standard = session.Standard,
        CanCapture = session.CanCapture,
        CanSkip = session.CanSkip,
        HighSkipped = session.HighSkipped,
        PerformedBy = session.PerformedBy,
        StartedUtc = session.StartedUtc,
        UpdatedUtc = session.UpdatedUtc,
        FinishedUtc = session.FinishedUtc,
        DosingPaused = session.DosingPaused,
        Stability = session.Stability is null ? null : new CalibrationStabilityDto
        {
            Stable = session.Stability.Stable,
            ReadyToCapture = session.Stability.ReadyToCapture,
            Label = session.Stability.Label,
            Drift = session.Stability.Drift,
            DriftUnit = session.Stability.DriftUnit,
            WindowSeconds = session.Stability.WindowSeconds,
            SampleCount = session.Stability.SampleCount,
            MinimumSamples = session.Stability.MinimumSamples,
            MaxDrift = session.Stability.MaxDrift,
            Rule = session.Stability.Rule
        }
    };

    private static CalibrationRecordDto CopyRecord(CalibrationRecordDto record) => new()
    {
        Id = record.Id,
        SensorId = record.SensorId,
        NodeId = record.NodeId,
        Metric = record.Metric,
        Kind = record.Kind,
        PerformedBy = record.PerformedBy,
        Result = record.Result,
        Notes = record.Notes,
        PointsJson = record.PointsJson,
        DueState = record.DueState,
        PerformedUtc = record.PerformedUtc,
        NextDueUtc = record.NextDueUtc
    };

    public Task SetOverrideAsync(Guid actuatorId, OverrideRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            _overrides[actuatorId] = request;
        return Task.CompletedTask;
    }

    public Task ClearOverrideAsync(Guid actuatorId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            _overrides.Remove(actuatorId);
        return Task.CompletedTask;
    }

    public Task<HistoryResponse> GetHistoryRangeAsync(string metric, string range, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (AirQualityReading.IsName(metric))
            return Task.FromResult(AirQualityHistory(metric, range));

        var installed = metric is "temperature" or "humidity" or "vpd" or "ph";
        var hours = range switch { "7d" => 24 * 7, "30d" => 24 * 30, _ => 24 };
        var from = _clock.UtcNow.AddHours(-hours);
        var to = _clock.UtcNow;
        var span = to - from;
        DateTimeOffset At(double fraction) => from + TimeSpan.FromTicks((long)(span.Ticks * Math.Clamp(fraction, 0, 1)));

        var points = new List<HistoryPointDto>();
        double[] shape = [];
        if (installed && metric == "humidity" && range is not ("7d" or "30d"))
        {
            shape = [81, 80, 79, 78, 76, 74, 63, 62, 63, 64, 65, 66, 67, 66, 68, 67, 65, 66, 70, 74, 81, 78, 80, 81];
        }
        else if (installed)
        {
            shape = new double[Math.Min(hours, 48)];
            for (var i = 0; i < shape.Length; i++)
            {
                var time = At(i / (double)Math.Max(1, shape.Length - 1));
                shape[i] = BuildReadings(time).Metrics.First(item => Slug(item.Metric) == metric).Value ?? 0;
            }
        }

        for (var i = 0; i < shape.Length; i++)
        {
            points.Add(new HistoryPointDto
            {
                Time = At(shape.Length == 1 ? 1 : i / (double)(shape.Length - 1)),
                Value = shape[i],
                Average = shape[i],
                SampleCount = 1
            });
        }

        var humidityDay = metric == "humidity" && range is not ("7d" or "30d");
        double? now = humidityDay ? 81 : points.LastOrDefault()?.Value;
        var bands = new List<HistoryBand>();
        if (installed)
        {
            bands.Add(new HistoryBand
            {
                FromUtc = At(0),
                ToUtc = At(0.25),
                Phase = "night",
                RangeLow = metric == "humidity" ? 70 : metric == "ph" ? 5.5 : metric == "vpd" ? 0.15 : 10,
                RangeHigh = metric == "humidity" ? 88 : metric == "ph" ? 6 : metric == "vpd" ? 0.5 : 12,
                WarnHigh = metric == "humidity" ? 93 : metric == "ph" ? 6.3 : metric == "vpd" ? 0.8 : 15
            });
            bands.Add(new HistoryBand
            {
                FromUtc = At(0.25),
                ToUtc = At(0.92),
                Phase = "day",
                RangeLow = metric == "humidity" ? 50 : metric == "ph" ? 5.5 : metric == "vpd" ? 0.8 : 20,
                RangeHigh = metric == "humidity" ? 70 : metric == "ph" ? 6 : metric == "vpd" ? 1.2 : 24,
                WarnHigh = metric == "humidity" ? 80 : metric == "ph" ? 6.3 : metric == "vpd" ? 1.5 : 27
            });
            bands.Add(new HistoryBand
            {
                FromUtc = At(0.92),
                ToUtc = At(1),
                Phase = "night",
                RangeLow = metric == "humidity" ? 70 : metric == "ph" ? 5.5 : metric == "vpd" ? 0.15 : 10,
                RangeHigh = metric == "humidity" ? 88 : metric == "ph" ? 6 : metric == "vpd" ? 0.5 : 12
            });
        }

        ActuatorRunDto Run(double start, double end) => new()
        {
            ActuatorId = DesignDashboard.PumpId,
            ActuatorKind = "pump",
            OnFromUtc = At(start),
            ToUtc = At(end)
        };

        return Task.FromResult(new HistoryResponse
        {
            Metric = metric,
            Bucket = range == "30d" ? "day" : "hour",
            SensorInstalled = installed,
            Range = range,
            Day = "rolling",
            From = from,
            To = to,
            Summary = new HistorySummary
            {
                Now = now,
                Min = humidityDay ? 58 : points.Count == 0 ? null : points.Min(point => point.Value),
                Max = humidityDay ? 82 : points.Count == 0 ? null : points.Max(point => point.Value),
                TodayMin = range is "7d" or "30d" ? null : humidityDay ? 58 : points.Count == 0 ? null : points.Min(point => point.Value),
                TodayMax = range is "7d" or "30d" ? null : humidityDay ? 82 : points.Count == 0 ? null : points.Max(point => point.Value),
                Average = points.Count == 0 ? null : points.Average(point => point.Value),
                TimeInTargetHours = !installed ? 0 : humidityDay ? 17 : hours * 0.9,
                TotalHours = range switch { "7d" => 24 * 7, "30d" => 24 * 30, _ => 24 }
            },
            Bands = bands,
            Points = points,
            ActuatorRuns = installed ? [Run(0.08, 0.16), Run(0.34, 0.46), Run(0.58, 0.66), Run(0.78, 0.88)] : []
        });
    }

    public Task AcknowledgeDashboardAlertAsync(long id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            _acknowledgedAlerts[id] = _clock.UtcNow;
        return Task.CompletedTask;
    }

    public Task AcknowledgeAllDashboardAlertsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dash = GetDashboardAsync(cancellationToken).GetAwaiter().GetResult();
        lock (_gate)
        {
            foreach (var alert in dash.ActiveAlerts.Where(alert => alert.Active && alert.AcknowledgedAt is null))
                _acknowledgedAlerts[alert.Id] = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AlertDto>> GetAlertHistoryAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dash = GetDashboardAsync(cancellationToken).GetAwaiter().GetResult();
        lock (_gate)
        {
            var history = dash.ActiveAlerts
                .Where(alert => alert.AcknowledgedAt is not null || alert.ClearedAt is not null || !alert.Active)
                .Select(CloneAlert)
                .ToList();
            foreach (var alarm in _alarms.Where(alarm => alarm.AcknowledgedAt is not null || alarm.ClearedAt is not null))
            {
                if (!long.TryParse(alarm.Id, System.Globalization.CultureInfo.InvariantCulture, out var id))
                    continue;
                if (history.Any(alert => alert.Id == id))
                    continue;
                history.Add(new AlertDto
                {
                    Id = id,
                    Severity = alarm.Severity == AlarmSeverity.Critical ? "critical" : "warning",
                    Category = "crop",
                    Message = alarm.Message,
                    Title = alarm.Message,
                    Value = alarm.ObservedValue,
                    CreatedAt = alarm.RaisedAt,
                    AcknowledgedAt = alarm.AcknowledgedAt,
                    ClearedAt = alarm.ClearedAt,
                    Active = alarm.ClearedAt is null
                });
            }

            return Task.FromResult<IReadOnlyList<AlertDto>>(history);
        }
    }

    private static AlertDto CloneAlert(AlertDto alert) => new()
    {
        Id = alert.Id,
        Severity = alert.Severity,
        Category = alert.Category,
        Key = alert.Key,
        Message = alert.Message,
        Value = alert.Value,
        Threshold = alert.Threshold,
        DeviceId = alert.DeviceId,
        CreatedAt = alert.CreatedAt,
        AcknowledgedAt = alert.AcknowledgedAt,
        ClearedAt = alert.ClearedAt,
        Active = alert.Active,
        Title = alert.Title,
        Detail = alert.Detail,
        ParameterKey = alert.ParameterKey,
        Unit = alert.Unit,
        Direction = alert.Direction,
        Note = alert.Note,
        AcknowledgedBy = alert.AcknowledgedBy,
        TargetText = alert.TargetText,
        Stage = alert.Stage,
        DurationSeconds = alert.DurationSeconds
    };

    public Task<SystemStatusDto> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var time = SnapshotTime();
        var status = DesignDashboard.SystemOk(time.ServerUtc);
        status.Time = time;
        status.ClockSynced = time.NtpEnabled && time.NtpSynced;
        return Task.FromResult(status);
    }

    public virtual Task<CameraConfigDto> GetCameraConfigAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new CameraConfigDto
        {
            Enabled = true,
            LocalStreamUrl = null,
            ProxyStreamUrl = "/api/camera/stream",
            CaptureLocalTimes = ["06:00", "18:00"],
            LastCapturedAtUtc = _clock.UtcNow.AddHours(-6),
            TotalStills = 0
        });
    }

    public virtual Task<CameraStillDto> CaptureCameraSnapshotAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new CameraStillDto
        {
            Id = _clock.UtcNow.ToUnixTimeSeconds(),
            CapturedAtUtc = _clock.UtcNow,
            Slot = "manual",
            ImageUrl = "/api/camera/stills/0/image",
            SizeBytes = MockCameraStreamClient.TentJpeg.Length,
            Width = 1280,
            Height = 720
        });
    }

    public Task<SystemTimeDto> GetSystemTimeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SnapshotTime());
    }

    public Task<SystemTimeDto> UpdateSystemTimeAsync(UpdateSystemTimeRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        SystemTimeDto updated;
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(request.TimeZoneId))
            {
                var zoneId = request.TimeZoneId.Trim();
                if (!DisplayTime.IsKnownZone(zoneId))
                    throw new HydroponicsApiException(400, "invalid timezone", $"Time zone '{zoneId}' is not valid.");
                _timeZoneId = zoneId;
            }

            if (request.UseNtp is bool useNtp)
                _ntpEnabled = useNtp;

            if (!_ntpEnabled)
            {
                if (!DisplayTime.TryParseUtc(request.UtcTime, out var utc) || !DisplayTime.IsInRange(utc))
                    throw new HydroponicsApiException(400, "invalid utcTime", "utcTime is missing or out of range.");
                _manualUtc = utc.ToUniversalTime();
                _manualAnchor = _clock.UtcNow;
                _ntpSynced = false;
            }
            else
            {
                _ntpSynced = true;
            }

            updated = SnapshotTimeUnlocked();
        }

        TimeChanged?.Invoke(this, updated);
        return Task.FromResult(updated);
    }

    private SystemTimeDto SnapshotTime()
    {
        lock (_gate)
            return SnapshotTimeUnlocked();
    }

    private SystemTimeDto SnapshotTimeUnlocked()
    {
        var utc = _ntpEnabled
            ? _clock.UtcNow.ToUniversalTime()
            : (_manualUtc + (_clock.UtcNow - _manualAnchor)).ToUniversalTime();
        var offset = DisplayTime.OffsetAt(_timeZoneId, utc, 0);
        return new SystemTimeDto
        {
            ServerUtc = utc,
            TimeZoneId = _timeZoneId,
            UtcOffsetSeconds = (int)offset.TotalSeconds,
            NtpEnabled = _ntpEnabled,
            NtpSynced = _ntpEnabled && _ntpSynced,
            TimeSource = _ntpEnabled ? "ntp" : "manual"
        };
    }

    public Task<MetricHistory> GetHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        string bucket,
        CancellationToken cancellationToken)
    {
        var history = GetHourlyHistoryAsync(metric, from, to, cancellationToken).GetAwaiter().GetResult();
        return Task.FromResult(new MetricHistory
        {
            Metric = history.Metric,
            Unit = history.Unit,
            Bucket = string.IsNullOrWhiteSpace(bucket) ? "hour" : bucket,
            Points = history.Points
        });
    }

    public Task<CurrentReadings> GetCurrentReadingsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(BuildReadings(_clock.UtcNow));
    }

    public Task<MetricHistory> GetHourlyHistoryAsync(
        MetricId metric,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var points = new List<HistoryPoint>();
        if (to > from)
        {
            var cursor = FloorHour(from);
            if (cursor < from)
                cursor = cursor.AddHours(1);

            while (cursor < to)
            {
                points.Add(BuildHistoryPoint(metric, cursor));
                cursor = cursor.AddHours(1);
            }
        }

        return Task.FromResult(new MetricHistory
        {
            Metric = metric,
            Unit = UnitFor(metric),
            Bucket = "hour",
            Points = points
        });
    }

    public Task<IReadOnlyList<ActuatorState>> GetActuatorsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            foreach (var runtime in _actuators.Values)
                Tick(runtime);
            return Task.FromResult<IReadOnlyList<ActuatorState>>(_actuators.Values.Select(ToState).ToList());
        }
    }

    public Task<ActuatorState> SetPowerAsync(ActuatorId id, bool on, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            runtime.BaselineOn = on;
            runtime.IsOn = on;
            runtime.Mode = on ? ActuatorMode.On : ActuatorMode.Off;
            ClearTimers(runtime);
            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<ActuatorState> SetManualOverrideAsync(
        ActuatorId id,
        bool on,
        TimeSpan expiresIn,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireSeconds(expiresIn, nameof(expiresIn));
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            ClearTimers(runtime);
            runtime.IsOn = on;
            runtime.Mode = ActuatorMode.ManualOverride;
            runtime.ManualOverrideExpiresAt = _clock.UtcNow.Add(expiresIn);
            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<ActuatorState> StartTimedRunAsync(ActuatorId id, TimeSpan duration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireSeconds(duration, nameof(duration));
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            ClearTimers(runtime);
            runtime.BaselineOn = false;
            runtime.IsOn = true;
            runtime.Mode = ActuatorMode.TimedRun;
            runtime.TimedRunEndsAt = _clock.UtcNow.Add(duration);
            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<ActuatorState> SetRecurringCycleAsync(
        ActuatorId id,
        TimeSpan onDuration,
        TimeSpan offDuration,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireSeconds(onDuration, nameof(onDuration));
        RequireSeconds(offDuration, nameof(offDuration));
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            ClearTimers(runtime);
            runtime.BaselineOn = false;
            runtime.IsOn = true;
            runtime.Mode = ActuatorMode.RecurringCycle;
            runtime.CycleOnSeconds = (int)onDuration.TotalSeconds;
            runtime.CycleOffSeconds = (int)offDuration.TotalSeconds;
            runtime.PhaseIsOn = true;
            runtime.PhaseEndsAt = _clock.UtcNow.Add(onDuration);
            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<ActuatorState> CancelTimerAsync(ActuatorId id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            switch (runtime.Mode)
            {
                case ActuatorMode.ManualOverride:
                    runtime.IsOn = runtime.BaselineOn;
                    runtime.Mode = runtime.BaselineOn ? ActuatorMode.On : ActuatorMode.Off;
                    ClearTimers(runtime);
                    break;
                case ActuatorMode.TimedRun:
                case ActuatorMode.RecurringCycle:
                    runtime.BaselineOn = false;
                    runtime.IsOn = false;
                    runtime.Mode = ActuatorMode.Off;
                    ClearTimers(runtime);
                    break;
                default:
                    throw new HydroponicsConflictException($"Actuator {id} has no timer to cancel.");
            }

            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<ActuatorState> ExtendTimerAsync(ActuatorId id, TimeSpan additional, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireSeconds(additional, nameof(additional));
        lock (_gate)
        {
            var runtime = Runtime(id);
            Tick(runtime);
            switch (runtime.Mode)
            {
                case ActuatorMode.ManualOverride when runtime.ManualOverrideExpiresAt is not null:
                    runtime.ManualOverrideExpiresAt = runtime.ManualOverrideExpiresAt.Value.Add(additional);
                    break;
                case ActuatorMode.TimedRun when runtime.TimedRunEndsAt is not null:
                    runtime.TimedRunEndsAt = runtime.TimedRunEndsAt.Value.Add(additional);
                    break;
                case ActuatorMode.RecurringCycle when runtime.PhaseEndsAt is not null:
                    runtime.PhaseEndsAt = runtime.PhaseEndsAt.Value.Add(additional);
                    break;
                default:
                    throw new HydroponicsConflictException($"Actuator {id} has no timer to extend.");
            }

            return Task.FromResult(Publish(runtime));
        }
    }

    public Task<IReadOnlyList<Schedule>> GetSchedulesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult<IReadOnlyList<Schedule>>(_schedules.Values.Select(Clone).ToList());
    }

    public Task<Schedule> UpsertScheduleAsync(Schedule schedule, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(schedule.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(schedule.Name);
        lock (_gate)
        {
            var copy = Clone(schedule);
            _schedules[copy.Id] = copy;
            return Task.FromResult(Clone(copy));
        }
    }

    public Task DeleteScheduleAsync(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        lock (_gate)
        {
            if (!_schedules.Remove(id))
                throw new HydroponicsNotFoundException($"Schedule '{id}' was not found.");
            return Task.CompletedTask;
        }
    }

    public Task<IReadOnlyList<Alarm>> GetAlarmsAsync(bool includeCleared, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IEnumerable<Alarm> query = _alarms;
            if (!includeCleared)
                query = query.Where(alarm => alarm.ClearedAt is null);
            return Task.FromResult<IReadOnlyList<Alarm>>(query.Select(Clone).ToList());
        }
    }

    public Task<Alarm> AcknowledgeAlarmAsync(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var alarm = _alarms.FirstOrDefault(item => item.Id == id)
                ?? throw new HydroponicsNotFoundException($"Alarm '{id}' was not found.");
            if (alarm.AcknowledgedAt is null)
            {
                alarm.AcknowledgedAt = _clock.UtcNow;
                AlarmChanged?.Invoke(this, Clone(alarm));
            }

            return Task.FromResult(Clone(alarm));
        }
    }

    public Task<GrowProfileCatalog> GetGrowProfilesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_catalog);
    }

    public Task<ActiveGrowStage> GetActiveStageAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult(CurrentStage());
    }

    public Task<ActiveGrowStage> SetActiveStageAsync(string stageId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(stageId);
        lock (_gate)
        {
            if (_catalog.Stages.All(stage => stage.Id != stageId))
                throw new HydroponicsNotFoundException($"Grow stage '{stageId}' was not found.");
            _activeStageId = stageId;
            return Task.FromResult(CurrentStage());
        }
    }

    public Task<DeviceHealthReport> GetDeviceHealthAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = _clock.UtcNow;
        return Task.FromResult(new DeviceHealthReport
        {
            Timestamp = now,
            Nodes =
            [
                new DeviceNodeHealth
                {
                    Id = "esp8266-sensor",
                    Role = DeviceRole.Sensor,
                    Online = true,
                    LastSeen = now,
                    FirmwareVersion = "0.1.0-mock",
                    WifiRssiDbm = -58,
                    FreeHeapBytes = 28_000,
                    ReportedChannels = ["temperature", "humidity", "ph"]
                },
                new DeviceNodeHealth
                {
                    Id = "esp8266-relay",
                    Role = DeviceRole.Relay,
                    Online = true,
                    LastSeen = now,
                    FirmwareVersion = "0.1.0-mock",
                    WifiRssiDbm = -51,
                    FreeHeapBytes = 24_000,
                    ReportedChannels = ["lights", "pump", "fan", "exhaust"]
                }
            ]
        });
    }

    /// <summary>Test and demo hook. The real backend raises alarms; the mock does not invent crop alarms.</summary>
    public Alarm RaiseSimulated(AlarmSeverity severity, string source, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        lock (_gate)
        {
            var alarm = new Alarm
            {
                Id = "sim-" + Guid.NewGuid().ToString("N"),
                Severity = severity,
                Source = source,
                Message = message,
                RaisedAt = _clock.UtcNow
            };
            _alarms.Add(alarm);
            var copy = Clone(alarm);
            AlarmChanged?.Invoke(this, copy);
            return copy;
        }
    }

    public Alarm ClearSimulated(string id)
    {
        lock (_gate)
        {
            var alarm = _alarms.FirstOrDefault(item => item.Id == id)
                ?? throw new HydroponicsNotFoundException($"Alarm '{id}' was not found.");
            alarm.ClearedAt ??= _clock.UtcNow;
            var copy = Clone(alarm);
            AlarmChanged?.Invoke(this, copy);
            return copy;
        }
    }

    private void SeedSchedules()
    {
        var everyDay = Enum.GetValues<DayOfWeek>().ToList();
        UpsertScheduleAsync(new Schedule
        {
            Id = "lights-photoperiod",
            Name = "Day-neutral photoperiod",
            Actuator = ActuatorId.Lights,
            Enabled = true,
            Pattern = SchedulePattern.DailyWindow,
            WindowStartLocal = new TimeOnly(6, 0),
            WindowEndLocal = new TimeOnly(22, 0),
            Days = everyDay
        }, CancellationToken.None).GetAwaiter().GetResult();

        UpsertScheduleAsync(new Schedule
        {
            Id = "pump-daytime",
            Name = "Daytime irrigation",
            Actuator = ActuatorId.Pump,
            Enabled = true,
            Pattern = SchedulePattern.ClockEvents,
            EventDurationMinutes = 3,
            EventTimesLocal =
            [
                new TimeOnly(7, 0),
                new TimeOnly(9, 0),
                new TimeOnly(11, 0),
                new TimeOnly(13, 0),
                new TimeOnly(15, 0),
                new TimeOnly(17, 0),
                new TimeOnly(19, 0)
            ],
            Days = everyDay
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private ActiveGrowStage CurrentStage()
    {
        var stage = _catalog.Stages.First(item => item.Id == _activeStageId);
        return new ActiveGrowStage { StageId = stage.Id, Stage = stage };
    }

    private ActuatorRuntime Runtime(ActuatorId id) =>
        _actuators.TryGetValue(id, out var runtime)
            ? runtime
            : throw new HydroponicsNotFoundException($"Actuator {id} was not found.");

    private ActuatorState Publish(ActuatorRuntime runtime)
    {
        var state = ToState(runtime);
        ActuatorChanged?.Invoke(this, state);
        return state;
    }

    private void Tick(ActuatorRuntime runtime)
    {
        var now = _clock.UtcNow;
        switch (runtime.Mode)
        {
            case ActuatorMode.ManualOverride when runtime.ManualOverrideExpiresAt is { } expiry && now >= expiry:
                runtime.IsOn = runtime.BaselineOn;
                runtime.Mode = runtime.BaselineOn ? ActuatorMode.On : ActuatorMode.Off;
                ClearTimers(runtime);
                break;
            case ActuatorMode.TimedRun when runtime.TimedRunEndsAt is { } end && now >= end:
                runtime.IsOn = false;
                runtime.BaselineOn = false;
                runtime.Mode = ActuatorMode.Off;
                ClearTimers(runtime);
                break;
            case ActuatorMode.RecurringCycle:
                AdvanceCycle(runtime, now);
                break;
        }
    }

    private static void AdvanceCycle(ActuatorRuntime runtime, DateTimeOffset now)
    {
        var guard = 0;
        while (runtime.PhaseEndsAt is { } end && now >= end && guard++ < 10_000)
        {
            var nextIsOn = runtime.PhaseIsOn != true;
            var seconds = nextIsOn ? runtime.CycleOnSeconds : runtime.CycleOffSeconds;
            if (seconds is null or <= 0)
                break;

            runtime.PhaseIsOn = nextIsOn;
            runtime.IsOn = nextIsOn;
            runtime.PhaseEndsAt = end.AddSeconds(seconds.Value);
        }
    }

    private static void ClearTimers(ActuatorRuntime runtime)
    {
        runtime.ManualOverrideExpiresAt = null;
        runtime.TimedRunEndsAt = null;
        runtime.CycleOnSeconds = null;
        runtime.CycleOffSeconds = null;
        runtime.PhaseEndsAt = null;
        runtime.PhaseIsOn = null;
    }

    private static ActuatorState ToState(ActuatorRuntime runtime) => new()
    {
        Id = runtime.Id,
        IsOn = runtime.IsOn,
        Mode = runtime.Mode,
        BaselineOn = runtime.BaselineOn,
        ManualOverrideExpiresAt = runtime.ManualOverrideExpiresAt,
        TimedRunEndsAt = runtime.TimedRunEndsAt,
        CycleOnSeconds = runtime.CycleOnSeconds,
        CycleOffSeconds = runtime.CycleOffSeconds,
        CyclePhaseEndsAt = runtime.PhaseEndsAt,
        CyclePhaseIsOn = runtime.PhaseIsOn
    };

    private static CurrentReadings BuildReadings(DateTimeOffset timestamp)
    {
        var (temperature, humidity) = SensorSimulation.Sample(timestamp);
        var vpd = ClimateMath.VaporPressureDeficitKpa(temperature, humidity);
        var ph = 5.9 + 0.05 * Math.Sin(timestamp.ToUnixTimeSeconds() / 7200.0);
        return new CurrentReadings
        {
            Timestamp = timestamp,
            Metrics =
            [
                Reading(MetricId.Temperature, temperature, ReadingQuality.Ok, timestamp, true),
                Reading(MetricId.Humidity, humidity, ReadingQuality.Ok, timestamp, true),
                Reading(MetricId.Ph, ph, ReadingQuality.Ok, timestamp, true),
                Reading(MetricId.Vpd, vpd, ReadingQuality.Derived, timestamp, true),
                Reading(MetricId.Ec, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.Co2, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.SolutionTemperature, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.ReservoirLevel, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.Dli, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.DissolvedOxygen, null, ReadingQuality.NotInstalled, null, false),
                Reading(MetricId.AirQuality, null, ReadingQuality.NotInstalled, null, false)
            ]
        };
    }

    private static HistoryPoint BuildHistoryPoint(MetricId metric, DateTimeOffset bucketStart)
    {
        if (!MetricInstalled(metric))
        {
            return new HistoryPoint
            {
                BucketStart = bucketStart,
                Value = null,
                Quality = ReadingQuality.NotInstalled
            };
        }

        var current = BuildReadings(bucketStart);
        var sample = current.Metrics.First(item => item.Metric == metric);
        return new HistoryPoint
        {
            BucketStart = bucketStart,
            Value = sample.Value,
            Quality = sample.Quality
        };
    }

    private static bool MetricInstalled(MetricId metric) => metric is MetricId.Temperature or MetricId.Humidity or MetricId.Ph or MetricId.Vpd;

    private static MetricReading Reading(MetricId metric, double? value, ReadingQuality quality, DateTimeOffset? sampledAt, bool installed) =>
        new()
        {
            Metric = metric,
            Value = value,
            Unit = UnitFor(metric),
            Quality = quality,
            Installed = installed,
            SampledAt = sampledAt
        };

    private double? TodayValue(IReadOnlyList<HistoryPointDto> points, DateTimeOffset to, bool min)
    {
        var zone = _timeZoneId;
        var endDay = DisplayTime.ToZone(to, zone, 0).Date;
        var values = points
            .Where(point => point.Value is not null && DisplayTime.ToZone(point.Time, zone, 0).Date == endDay)
            .Select(point => point.Value!.Value)
            .ToList();
        if (values.Count == 0)
            return null;
        return min ? values.Min() : values.Max();
    }

    private HistoryResponse AirQualityHistory(string metric, string range)
    {
        _ = metric;
        var hours = range switch { "7d" => 24 * 7, "30d" => 24 * 30, _ => 24 };
        var from = _clock.UtcNow.AddHours(-hours);
        var to = _clock.UtcNow;
        // Example counts whose median is the usual level. The last point is about +3%.
        // The ±20% near band is an assumption, not a backend threshold.
        double[] shape =
        [
            390, 398, 406, 412, 414, 410, 404, 394,
            391, 388, 382, 374, 366, 362, 370, 378,
            384, 386, 387, 389, 390, 402, 410, 402
        ];
        var count = shape.Length;
        DateTimeOffset At(double fraction) => from + TimeSpan.FromTicks((long)((to - from).Ticks * Math.Clamp(fraction, 0, 1)));
        var points = shape.Select((value, index) => new HistoryPointDto
        {
            Time = At(index / (double)(count - 1)),
            Value = value,
            Average = value,
            Min = value - 4,
            Max = value + 4,
            SampleCount = 12
        }).ToList();
        return new HistoryResponse
        {
            Metric = AirQualityReading.MetricName,
            Bucket = range == "30d" ? "day" : "hour",
            SensorInstalled = true,
            Range = range,
            From = from,
            To = to,
            Summary = new HistorySummary
            {
                Now = 402,
                Min = points.Min(point => point.Value),
                Max = points.Max(point => point.Value),
                TodayMin = TodayValue(points, to, min: true),
                TodayMax = TodayValue(points, to, min: false),
                Average = points.Average(point => point.Value)
            },
            Bands =
            [
                new HistoryBand { FromUtc = At(0), ToUtc = At(0.25), Phase = "night" },
                new HistoryBand { FromUtc = At(0.25), ToUtc = At(0.92), Phase = "day" },
                new HistoryBand { FromUtc = At(0.92), ToUtc = At(1), Phase = "night" }
            ],
            Points = points,
            ActuatorRuns =
            [
                new ActuatorRunDto { ActuatorId = DesignDashboard.PumpId, ActuatorKind = "pump", OnFromUtc = At(0.08), ToUtc = At(0.16) },
                new ActuatorRunDto { ActuatorId = DesignDashboard.PumpId, ActuatorKind = "pump", OnFromUtc = At(0.34), ToUtc = At(0.46) },
                new ActuatorRunDto { ActuatorId = DesignDashboard.PumpId, ActuatorKind = "pump", OnFromUtc = At(0.58), ToUtc = At(0.66) },
                new ActuatorRunDto { ActuatorId = DesignDashboard.PumpId, ActuatorKind = "pump", OnFromUtc = At(0.78), ToUtc = At(0.88) }
            ]
        };
    }

    private static string UnitFor(MetricId metric) => metric switch
    {
        MetricId.Temperature or MetricId.SolutionTemperature => "C",
        MetricId.Humidity or MetricId.ReservoirLevel => "%",
        MetricId.Ph => "pH",
        MetricId.AirQuality => "counts",
        MetricId.Vpd => "kPa",
        MetricId.Ec => "mS/cm",
        MetricId.Co2 => "ppm",
        MetricId.Dli => "mol/m2/d",
        MetricId.DissolvedOxygen => "mg/L",
        _ => ""
    };

    private static DateTimeOffset FloorHour(DateTimeOffset value) =>
        new(value.Year, value.Month, value.Day, value.Hour, 0, 0, TimeSpan.Zero);

    private static void RequireSeconds(TimeSpan duration, string parameterName)
    {
        if (duration.Ticks <= 0 || duration.TotalSeconds > ActuatorCommandRules.MaxMinutes * 60.0)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                duration,
                $"Duration must be positive and at most {ActuatorCommandRules.MaxMinutes} minutes.");
        }
    }

    private ProfileDocument BuildProfile()
    {
        var stage = _catalog.Stages.First(item => item.Id == "fruiting");
        var rows = stage.Parameters.Select(MapSetpoint).ToList();
        rows.AddRange(_catalog.StageIndependent.Select(MapSetpoint));
        return new ProfileDocument
        {
            Key = "fruiting",
            Name = stage.Name,
            ShortName = "Fruiting",
            Setpoints = rows
        };
    }

    private static SetpointDto MapSetpoint(StageParameterSetpoint parameter)
    {
        var unit = parameter.Unit is "C" or "degC" || parameter.Id.EndsWith("_c", StringComparison.Ordinal) ? "degC" : parameter.Unit;
        return new SetpointDto
        {
            Key = parameter.Id,
            Label = parameter.Label ?? parameter.Id,
            Unit = unit,
            Target = parameter.Target,
            RangeLow = parameter.RangeLow,
            RangeHigh = parameter.RangeHigh,
            WarnLow = parameter.WarningLow,
            WarnHigh = parameter.WarningHigh,
            CritLow = parameter.CriticalLow,
            CritHigh = parameter.CriticalHigh,
            Hysteresis = parameter.Hysteresis,
            PersistenceSeconds = parameter.PersistenceSeconds,
            CriticalPersistenceSeconds = parameter.CriticalPersistenceSeconds,
            Basis = parameter.Basis,
            BasisBadge = parameter.Basis switch
            {
                "engineering judgment" => "EJ",
                "derived" => "Derived",
                "source-adapted" => "Adapted",
                _ => "Source"
            },
            Applies = parameter.Id.Contains("night", StringComparison.Ordinal) ? "night"
                : parameter.Id.Contains("day", StringComparison.Ordinal) ? "day"
                : "always",
            Notes = parameter.Notes,
            Sources = [.. parameter.Sources]
        };
    }

    private static string? AlarmRule(double? low, double? high)
    {
        var parts = new List<string>();
        if (low is double lo)
            parts.Add("value < " + lo.ToString(CultureInfo.InvariantCulture));
        if (high is double hi)
            parts.Add("value > " + hi.ToString(CultureInfo.InvariantCulture));
        return parts.Count == 0 ? null : string.Join(" or ", parts);
    }

    private static ProfileDocument Clone(ProfileDocument profile) => new()
    {
        Key = profile.Key,
        Name = profile.Name,
        ShortName = profile.ShortName,
        Setpoints = profile.Setpoints.Select(item => new SetpointDto
        {
            Key = item.Key,
            Label = item.Label,
            Unit = item.Unit,
            Target = item.Target,
            RangeLow = item.RangeLow,
            RangeHigh = item.RangeHigh,
            WarnLow = item.WarnLow,
            WarnHigh = item.WarnHigh,
            CritLow = item.CritLow,
            CritHigh = item.CritHigh,
            Hysteresis = item.Hysteresis,
            PersistenceSeconds = item.PersistenceSeconds,
            CriticalPersistenceSeconds = item.CriticalPersistenceSeconds,
            Basis = item.Basis,
            BasisBadge = item.BasisBadge,
            Applies = item.Applies,
            Notes = item.Notes,
            Sources = [.. item.Sources],
            IsCustomized = item.IsCustomized,
            AlarmWhenWarning = item.AlarmWhenWarning,
            AlarmWhenCritical = item.AlarmWhenCritical
        }).ToList()
    };

    private static string Slug(MetricId metric) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(metric.ToString());

    private static Schedule Clone(Schedule schedule) => new()
    {
        Id = schedule.Id,
        Name = schedule.Name,
        Actuator = schedule.Actuator,
        Enabled = schedule.Enabled,
        Pattern = schedule.Pattern,
        WindowStartLocal = schedule.WindowStartLocal,
        WindowEndLocal = schedule.WindowEndLocal,
        EventTimesLocal = [.. schedule.EventTimesLocal],
        EventDurationMinutes = schedule.EventDurationMinutes,
        Days = [.. schedule.Days]
    };

    private static Alarm Clone(Alarm alarm) => new()
    {
        Id = alarm.Id,
        Severity = alarm.Severity,
        Source = alarm.Source,
        Message = alarm.Message,
        ObservedValue = alarm.ObservedValue,
        Threshold = alarm.Threshold,
        RaisedAt = alarm.RaisedAt,
        AcknowledgedAt = alarm.AcknowledgedAt,
        ClearedAt = alarm.ClearedAt
    };

    private sealed class ActuatorRuntime(ActuatorId id)
    {
        public ActuatorId Id { get; } = id;
        public bool IsOn { get; set; }
        public bool BaselineOn { get; set; }
        public ActuatorMode Mode { get; set; } = ActuatorMode.Off;
        public DateTimeOffset? ManualOverrideExpiresAt { get; set; }
        public DateTimeOffset? TimedRunEndsAt { get; set; }
        public int? CycleOnSeconds { get; set; }
        public int? CycleOffSeconds { get; set; }
        public DateTimeOffset? PhaseEndsAt { get; set; }
        public bool? PhaseIsOn { get; set; }
    }
}
