using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;

namespace Hydroponics.ApiClient.Mock;

/// <summary>
/// Populated fruiting-day dashboard in the UI contract shape. Temperatures are Celsius.
/// The contract's own sample is the empty "starting" case; this one is the designed home,
/// with <c>targetStage</c> fruiting and a 14-day <c>days</c> array.
/// </summary>
public static class DesignDashboard
{
    public static readonly Guid LightsId = Guid.Parse("55555555-5555-4555-8555-555555555555");
    public static readonly Guid PumpId = Guid.Parse("66666666-6666-4666-8666-666666666666");
    public static readonly Guid FanId = Guid.Parse("77777777-7777-4777-8777-777777777777");
    public static readonly Guid ExhaustId = Guid.Parse("88888888-8888-4888-8888-888888888888");
    public static readonly Guid RelayDeviceId = Guid.Parse("22222222-2222-4222-8222-222222222222");

    public static DashboardResponse Home(DateTimeOffset now) => new()
    {
        GeneratedAt = now,
        ActiveStage = "vegetative",
        DayPhase = "day",
        TargetStage = "fruiting",
        DailyStatusRule = "agreed",
        OverallStatus = "warning",
        OverallStatusText = "2 warnings",
        Mode = "Simulated",
        ActiveStageName = "Vegetative",
        StageShortName = "Vegetative",
        Banner = new DashboardBanner
        {
            Severity = "warning",
            Title = "Humidity high",
            Detail = "Above warning 80 % for 40 min",
            MoreCount = 1,
            AlertId = 2
        },
        Startup = new DashboardStartup { State = "normal" },
        Metrics =
        [
            Metric("temperature", true, 22.444, "C", "C", "ok", null, 21, 20, 24, "air_temp_day_c", "air_temp_day_c", 21, 20, 24, Days(now, "GGGGGGGGWGGGGG")),
            Metric("humidity", true, 81, "%", "%", "high", "high", 65, 50, 70, "rh_day_pct", null, null, null, null, Days(now, "GGGGGGGGGGGWWW")),
            Metric("vpd", true, 0.52, "kPa", "kPa", "ok", null, 1.0, 0.8, 1.2, "vpd_day_kpa", null, null, null, null, Days(now, "NNGGGGGGGGGGGG")),
            Metric("ph", true, 5.9, "pH", "pH", "ok", null, 5.8, 5.5, 6.0, "ph", null, null, null, null, Days(now, "GGGGWGGGGCGGGG")),
            Metric("ec", false, null, "mS/cm", "mS/cm", "notInstalled", null, 1.0, 0.9, 1.2, "ec_ms_cm", null, null, null, null, Days(now, "NNNNNNNNNNNNNN")),
            Metric("co2", false, null, "ppm", "ppm", "notInstalled", null, 800, 600, 1000, "co2_ppm", null, null, null, null, Days(now, "NNNNNNNNNNNNNN")),
            Metric("solutionTemperature", false, null, "C", "C", "notInstalled", null, 18, 16, 20, "solution_temp_c", null, null, null, null, Days(now, "NNNNNNNNNNNNNN")),
            Metric("reservoirLevel", false, null, "%", "%", "notInstalled", null, 80, 50, 95, "reservoir_level_pct", null, null, null, null, Days(now, "NNNNNNNNNNNNNN")),
            Metric("dli", false, null, "mol", "mol", "notInstalled", null, 20, 15, 25, "dli_mol", "dli_mol", 20, 15, 25, Days(now, "NNNNNNNNNNNNNN"), 12, 28, 8, 30),
            Metric("dissolvedOxygen", false, null, "mg/L", "mg/L", "notInstalled", null, 8, 7, null, "do_mg_l", null, null, null, null, Days(now, "NNNNNNNNNNNNNN")),
            Metric("airQuality", true, 402, "counts", "counts", "ok", null, null, null, null, null, null, null, null, null, Days(now, "NNNNNNNNNNNNNN"))
        ],
        Readings =
        [
            new ReadingDto
            {
                DeviceId = Guid.Parse("11111111-1111-4111-8111-111111111111"),
                Metric = "airQuality",
                Value = 402,
                Unit = "counts",
                RecordedAt = now,
                Quality = "valid",
                Derived = false
            }
        ],
        Actuators =
        [
            Actuator("light", LightsId, "Lights", 0, true, "auto", null, null, null, now),
            Actuator("pump", PumpId, "Irrigation pump", 1, false, "auto", "Next 3:00", null, null, now),
            Actuator("fan", FanId, "Circulation fan", 2, true, "manual", null, 24 * 60, false, now),
            Actuator("exhaust", ExhaustId, "Exhaust fan", 3, false, "manual", null, 12 * 60, false, now)
        ],
        ActiveAlerts =
        [
            Alert(1, "critical", "crop", "humidity.high", "Humidity critical high", "Above critical 90 % for 6 min", Wall(now, 21, 21), 92, 90, "%RH", "high", "50–70 %", 6 * 60),
            Alert(2, "warning", "crop", "humidity.high", "Humidity high", "Above warning 80 % for 40 min", Wall(now, 20, 47), 81, 80, "%RH", "high", "50–70 %", 40 * 60),
            Alert(3, "sensorFault", "sensorFault", "ph.fault", "pH probe not responding", "No valid reading within the stale limit.", Wall(now, 21, 18), null, null, null, null),
            Alert(4, "maintenance", "maintenance", "ph.calibration", "pH probe needs calibration", "No calibration on record", Wall(now, 6, 0), null, null, null, null)
        ]
    };

    public static DashboardResponse Startup(DateTimeOffset now)
    {
        var dash = Home(now);
        dash.Startup = new DashboardStartup
        {
            State = "starting",
            Title = "Starting up",
            Detail = "The first temperature and humidity samples have not arrived."
        };
        dash.Banner = null;
        dash.ActiveAlerts.Clear();
        dash.OverallStatus = "ok";
        dash.OverallStatusText = "Starting up";
        foreach (var metric in dash.Metrics.Where(item => item.Installed))
        {
            metric.Value = null;
            metric.Status = "noData";
        }

        dash.Readings.Clear();

        var pump = dash.Actuators.First(item => item.Kind == "pump");
        pump.On = true;
        pump.Mode = "auto";
        pump.Reason = "Restarts automatically at boot";
        if (pump.Cycle is not null)
            pump.Cycle.Phase = "on";
        var lights = dash.Actuators.First(item => item.Kind == "light");
        lights.Reason = "Schedule · AUTO";
        foreach (var actuator in dash.Actuators.Where(item => item.Kind is "fan" or "exhaust"))
        {
            actuator.Mode = "auto";
            actuator.Override = null;
            actuator.Reason = null;
        }

        return dash;
    }

    public static DashboardResponse Held(DateTimeOffset now)
    {
        var dash = Startup(now);
        dash.Startup = new DashboardStartup
        {
            State = "held",
            Title = "Pump held off",
            Detail = "Pump held off: low-low cutoff",
            HeldReason = "Pump held off: low-low cutoff"
        };
        dash.OverallStatusText = "Pump held off";
        var pump = dash.Actuators.First(item => item.Kind == "pump");
        pump.On = false;
        pump.Held = true;
        pump.HeldReason = "Pump held off: low-low cutoff";
        pump.Reason = "Pump held off: low-low cutoff";
        return dash;
    }

    public static CalibrationWizardDto Wizard() => new()
    {
        Metric = "ph",
        TemperatureCompensated = false,
        Note = "Atlas EZO order. The 7.00 mid point clears any prior calibration. pH is not temperature-compensated because no solution temperature sensor is installed. Capturing a point only logs a calibration record; this server does not send a probe command.",
        Steps =
        [
            new CalibrationStepDto { Order = 1, Kind = "prepare", Name = "Prepare", Standard = null, Required = true, ClearsPrior = false },
            new CalibrationStepDto { Order = 2, Kind = "mid", Name = "Mid 7.00", Standard = 7, Required = true, ClearsPrior = true },
            new CalibrationStepDto { Order = 3, Kind = "low", Name = "Low 4.00", Standard = 4, Required = true, ClearsPrior = false },
            new CalibrationStepDto { Order = 4, Kind = "high", Name = "High 10.00", Standard = 10, Required = false, ClearsPrior = false },
            new CalibrationStepDto { Order = 5, Kind = "finish", Name = "Finish", Standard = null, Required = true, ClearsPrior = false }
        ]
    };

    public static SystemStatusDto SystemOk(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return new SystemStatusDto
        {
            OverallHealth = "ok",
            HealthReasons = [],
            ServerVersion = "1.0.0",
            ServerStartedUtc = utc.AddDays(-12).AddHours(-4),
            ServerUptimeSeconds = 15342.6,
            Hostname = "raspberrypi",
            HostUptimeSeconds = 15410,
            IpAddresses = ["192.168.1.50"],
            WifiSsid = "Greenhouse",
            WifiSignalDbm = -52,
            CpuTempC = 47.8,
            CpuThrottled = false,
            UnderVoltage = false,
            UnderVoltageSinceBoot = false,
            CpuLoadPercent = 6.4,
            Load1m = 0.31,
            MemoryUsedPercent = 28.7,
            MemoryTotalMb = 3792,
            DiskFreeGb = 21.4,
            DiskUsedPercent = 24.1,
            FilesystemReadOnly = false,
            DatabaseSizeMb = 1.82,
            ClockSynced = true,
            LastSensorReadingUtc = utc.AddSeconds(-12),
            ActiveAlertCount = 2,
            Devices =
            [
                new SystemDeviceDto
                {
                    Id = "esp-sensor", Name = "Tent Sensor", Role = "sensor", Online = true,
                    LastSeenUtc = utc.AddSeconds(-3), WifiSignalDbm = -58, FirmwareVersion = "sensor-0.1.0",
                    IpAddress = "192.168.1.21", UptimeSeconds = 15301
                },
                new SystemDeviceDto
                {
                    Id = "esp-relay", Name = "Tent Relays", Role = "relay", Online = true,
                    LastSeenUtc = utc.AddSeconds(-5), WifiSignalDbm = -61, FirmwareVersion = "relay-0.1.0",
                    IpAddress = "192.168.1.22", UptimeSeconds = 15290
                }
            ],
            Services =
            [
                new SystemServiceDto { Name = "polling", Status = "running", LastRunUtc = utc.AddSeconds(-2) },
                new SystemServiceDto { Name = "aggregation", Status = "running", LastRunUtc = utc.AddMinutes(-2) },
                new SystemServiceDto { Name = "scheduler", Status = "running", LastRunUtc = utc.AddSeconds(-1) },
                new SystemServiceDto { Name = "automation", Status = "running", LastRunUtc = utc.AddSeconds(-1) },
                new SystemServiceDto { Name = "timers", Status = "running", LastRunUtc = utc.AddSeconds(-60) }
            ]
        };
    }

    private static DashboardMetricDto Metric(
        string metric, bool installed, double? value, string unit, string displayUnit, string status, string? direction,
        double? target, double? low, double? high, string? parameterKey, string? lightsOnKey,
        double? lightsOnTarget, double? lightsOnLow, double? lightsOnHigh, List<DayStatusDto> days,
        double? warnLow = null, double? warnHigh = null, double? critLow = null, double? critHigh = null) => new()
    {
        Metric = metric,
        Installed = installed,
        Value = value,
        Unit = unit,
        DisplayUnit = displayUnit,
        Status = installed ? status : "notInstalled",
        Direction = direction,
        Target = target,
        RangeLow = low,
        RangeHigh = high,
        WarnLow = warnLow,
        WarnHigh = warnHigh,
        CritLow = critLow,
        CritHigh = critHigh,
        ParameterKey = parameterKey,
        LightsOnParameterKey = lightsOnKey,
        LightsOnTarget = lightsOnTarget,
        LightsOnRangeLow = lightsOnLow,
        LightsOnRangeHigh = lightsOnHigh,
        Days = days,
        Days30 = ExtendDays30(days)
    };

    private static List<DayStatusDto> ExtendDays30(IReadOnlyList<DayStatusDto> days)
    {
        var today = DateOnly.Parse(days[^1].Date);
        var history = days.ToDictionary(day => day.Date, day => day.Status, StringComparer.Ordinal);
        return Enumerable.Range(0, 30)
            .Select(index =>
            {
                var date = today.AddDays(index - 29);
                var key = date.ToString("yyyy-MM-dd");
                return new DayStatusDto { Date = key, Status = history.GetValueOrDefault(key, "noData") };
            })
            .ToList();
    }

    private static DateTimeOffset Wall(DateTimeOffset now, int hour, int minute)
    {
        var local = now.ToLocalTime();
        return new DateTimeOffset(local.Year, local.Month, local.Day, hour, minute, 0, local.Offset);
    }

    private static ActuatorDto Actuator(
        string kind, Guid id, string name, int relay, bool on, string mode, string? reason, int? remainingSeconds, bool? untilAuto, DateTimeOffset now) => new()
    {
        Id = id,
        DeviceId = RelayDeviceId,
        Kind = kind,
        Name = name,
        RelayIndex = relay,
        On = on,
        Mode = mode,
        Reason = reason,
        Held = false,
        Override = mode == "manual"
            ? new ActuatorOverrideDto
            {
                On = on,
                RemainingSeconds = untilAuto == true ? null : remainingSeconds,
                UntilAuto = untilAuto == true,
                EndsAt = untilAuto == true || remainingSeconds is null ? null : now.AddSeconds(remainingSeconds.Value)
            }
            : null,
        Cycle = kind == "pump"
            ? new ActuatorCycleDto
            {
                Phase = on ? "on" : "off",
                RemainingSeconds = 180,
                NextChangeAt = now.AddMinutes(3)
            }
            : null,
        Timer = kind == "pump"
            ? new TimerDto
            {
                Kind = "cycle",
                Id = id,
                ActuatorId = id,
                ActuatorName = name,
                DesiredOn = on,
                RemainingSeconds = 180,
                Phase = on ? "on" : "off",
                PhaseRemainingSeconds = 180,
                Enabled = true
            }
            : null
    };

    private static AlertDto Alert(
        long id, string severity, string category, string key, string title, string detail,
        DateTimeOffset created, double? value, double? threshold, string? unit, string? direction,
        string? targetText = null, double? durationSeconds = null) => new()
    {
        Id = id,
        Severity = severity,
        Category = category,
        Key = key,
        Message = string.IsNullOrWhiteSpace(detail) ? title : $"{title}. {detail}",
        Title = title,
        Detail = detail,
        Value = value,
        Threshold = threshold,
        Unit = unit,
        Direction = direction,
        TargetText = targetText,
        DurationSeconds = durationSeconds,
        CreatedAt = created,
        Active = true,
        Stage = "fruiting"
    };

    public static List<DayStatusDto> Days(DateTimeOffset now, string letters)
    {
        letters = letters.PadLeft(14, 'N');
        if (letters.Length > 14)
            letters = letters[^14..];

        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        }
        catch (TimeZoneNotFoundException)
        {
            zone = TimeZoneInfo.Utc;
        }

        var local = TimeZoneInfo.ConvertTime(now, zone).Date;
        var days = new List<DayStatusDto>(14);
        for (var i = 0; i < 14; i++)
        {
            days.Add(new DayStatusDto
            {
                Date = local.AddDays(i - 13).ToString("yyyy-MM-dd"),
                Status = letters[i] switch
                {
                    'G' => "within",
                    'W' => "warning",
                    'C' => "critical",
                    _ => "noData"
                }
            });
        }

        return days;
    }
}
