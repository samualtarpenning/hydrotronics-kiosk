using System.Globalization;
using System.Text.Json;
using Hydroponics.ApiClient.Http;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Screens;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;

namespace Hydroponics.Tests;

public class ContractScreenTests
{
    [Fact]
    public void Dashboard_keeps_installed_apart_from_status_and_shows_fahrenheit()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var dash = DesignDashboard.Home(now);
        Assert.Equal("fruiting", dash.TargetStage);
        Assert.Equal("vegetative", dash.ActiveStage);
        Assert.Equal("agreed", dash.DailyStatusRule);
        var dli = dash.Metrics.Single(metric => metric.Metric == "dli");
        Assert.False(dli.Installed);
        Assert.Equal("notInstalled", dli.Status);
        Assert.Equal("mol", dli.Unit);
        Assert.Equal("mol", dli.DisplayUnit);
        Assert.Equal("dli_mol", dli.ParameterKey);
        Assert.Equal("dli_mol", dli.LightsOnParameterKey);
        Assert.Equal(20, dli.Target);
        Assert.Equal(12, dli.WarnLow);
        Assert.Equal(30, dli.CritHigh);
        Assert.Equal(14, dli.Days.Count);
        Assert.All(dli.Days, day => Assert.Equal("noData", day.Status));
        Assert.Equal("normal", dash.Startup?.State);

        var home = Apply(dash);
        Assert.Equal("Fruiting", home.StageText);
        Assert.Equal("72.4", home.Temperature.ValueText);
        Assert.Equal("°F", home.Temperature.UnitText);
        Assert.Equal("68–75 °F", home.Temperature.TargetText);
        Assert.Equal("C", dash.Metrics.Single(metric => metric.Metric == "temperature").DisplayUnit);
        Assert.True(home.Ph.IsInstalled);
        Assert.Equal("5.9", home.Ph.ValueText);
        Assert.Equal("OK", home.Ph.StatusText);
        Assert.False(home.Ec.IsInstalled);
        Assert.False(home.Co2.IsInstalled);
        Assert.False(home.SolutionTemp.IsInstalled);
        Assert.False(home.Reservoir.IsInstalled);
        Assert.False(home.Dli.IsInstalled);
        Assert.False(home.Do.IsInstalled);
        Assert.Equal("Humidity high", home.BannerTitle);
        Assert.Equal("Above warning 80 % for 40 min", home.BannerDetail);
        Assert.Equal("Next 3:00", home.Pumps.StateText);
        Assert.Equal("MANUAL 24m", home.Fans.ModeText);
        Assert.Equal(14, home.Humidity.DayHistory.Length);
        Assert.Equal('G', home.Humidity.DayHistory[0]);
        Assert.Equal('W', home.Humidity.DayHistory[^1]);
        Assert.Contains('C', home.Ph.DayHistory);
        Assert.Equal(2, home.ActiveAlarmCount);

        var starting = DesignDashboard.Startup(now);
        var ph = starting.Metrics.Single(metric => metric.Metric == "ph");
        Assert.True(ph.Installed);
        Assert.Equal("noData", ph.Status);
        Assert.Null(ph.Value);
        var started = Apply(starting);
        Assert.Equal("NO DATA", started.Ph.StatusText);
        Assert.Equal("—", started.Ph.ValueText);
        Assert.True(started.Ph.IsInstalled);
        Assert.Equal("starting", starting.Startup?.State);

        var held = DesignDashboard.Held(now);
        Assert.Equal("held", held.Startup?.State);
        Assert.Equal("Pump held off", held.Startup?.Title);
        Assert.Equal("Pump held off: low-low cutoff", held.Startup?.Detail);
        Assert.Equal("Pump held off: low-low cutoff", held.Startup?.HeldReason);
        var heldHome = Apply(held);
        Assert.True(heldHome.PumpHeldOff);
        Assert.Equal("Pump held off", heldHome.PumpHeldReason);
        Assert.Equal("Pump held off: low-low cutoff", heldHome.StartupDetail);

        var fan = dash.Actuators.Single(actuator => actuator.Kind == "fan");
        fan.Override = new ActuatorOverrideDto { On = true, UntilAuto = true, RemainingSeconds = null };
        Assert.Equal("Until Auto", Apply(dash).Fans.ModeText);
    }

    [Fact]
    public void Day_strip_is_fourteen_local_days_oldest_first()
    {
        var now = new DateTimeOffset(2026, 12, 16, 18, 0, 0, TimeSpan.Zero);
        var days = DesignDashboard.Days(now, "NWGCNNNNNNNNNN");
        Assert.Equal(14, days.Count);
        Assert.Equal("noData", days[0].Status);
        Assert.Equal("warning", days[1].Status);
        Assert.Equal("within", days[2].Status);
        Assert.Equal("critical", days[3].Status);
        Assert.Equal("noData", days[^1].Status);
        Assert.True(string.CompareOrdinal(days[0].Date, days[^1].Date) < 0);
        Assert.Equal("NWGCNNNNNNNNNN", ScreenMapper.Letters(days));
    }

    [Fact]
    public void Override_body_omits_the_thirty_minute_duration_and_names_until_auto()
    {
        var halfHour = JsonSerializer.Serialize(new OverrideRequest { On = true }, HydroponicsJsonContext.Default.OverrideRequest);
        Assert.Equal("""{"on":true}""", halfHour);

        var hour = JsonSerializer.Serialize(
            new OverrideRequest { On = true, DurationSeconds = 3600 },
            HydroponicsJsonContext.Default.OverrideRequest);
        Assert.Contains("\"durationSeconds\":3600", hour, StringComparison.Ordinal);
        Assert.DoesNotContain("untilAuto", hour, StringComparison.Ordinal);

        var until = JsonSerializer.Serialize(
            new OverrideRequest { On = false, UntilAuto = true },
            HydroponicsJsonContext.Default.OverrideRequest);
        Assert.Contains("\"untilAuto\":true", until, StringComparison.Ordinal);
        Assert.DoesNotContain("durationSeconds", until, StringComparison.Ordinal);
    }

    [Fact]
    public void Startup_lists_the_four_real_devices_and_hides_a_missing_reservoir_hold()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var chrome = new TopBarViewModel();
        var controls = new ControlsViewModel(chrome);
        ScreenMapper.ApplyDashboard(
            DesignDashboard.Startup(now),
            new HomeViewModel(),
            controls,
            new AlarmsViewModel(chrome),
            chrome,
            new SystemViewModel(),
            new ProfileEditorViewModel());
        Assert.Equal("Starting up", controls.BannerTitle);
        Assert.Equal("The first temperature and humidity samples have not arrived.", controls.BannerDetail);
        Assert.Equal(
            ["Irrigation pump", "Lights", "Circulation fan", "Exhaust fan"],
            controls.StartupRows.Select(row => row.Name).ToArray());
        Assert.DoesNotContain(controls.StartupRows, row => row.Name.Contains("Dosing", StringComparison.Ordinal) || row.Name.Contains("Aeration", StringComparison.Ordinal));

        var held = DesignDashboard.Held(now);
        held.Startup!.Detail = "Pump held off: reservoir low";
        held.Startup.HeldReason = "Pump held off: reservoir low";
        var pump = held.Actuators.Single(item => item.Kind == "pump");
        pump.HeldReason = "Pump held off: reservoir low";
        var home = new HomeViewModel();
        ScreenMapper.ApplyDashboard(held, home, controls, new AlarmsViewModel(chrome), chrome, new SystemViewModel(), new ProfileEditorViewModel());
        Assert.Equal("Pump held off", home.PumpHeldReason);
        Assert.Equal("Pump held off: low-low cutoff", home.StartupDetail);
        Assert.Equal("Pump held off", controls.BannerTitle);
        Assert.Equal("Pump held off: low-low cutoff", controls.StartupRows.Single(row => row.Name == "Irrigation pump").Detail);

        held.Metrics.Single(item => item.Metric == "reservoirLevel").Installed = true;
        ScreenMapper.ApplyDashboard(held, home, controls, new AlarmsViewModel(chrome), chrome, new SystemViewModel(), new ProfileEditorViewModel());
        Assert.Equal("Pump held off: reservoir low", home.StartupDetail);
        Assert.Equal("Pump held off: reservoir low", controls.StartupRows.Single(row => row.Name == "Irrigation pump").Detail);
    }

    [Fact]
    public void Alarm_target_drops_a_trailing_stage_and_bound_text_uses_the_threshold()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var dash = DesignDashboard.Home(now);
        dash.ActiveAlerts[1].TargetText = "50–70 % · Vegetative";
        var alarms = new AlarmsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyDashboard(dash, new HomeViewModel(), new ControlsViewModel(alarms.Chrome), alarms, alarms.Chrome, new SystemViewModel(), new ProfileEditorViewModel());
        var warning = alarms.Visible.Single(row => row.Title == "Humidity high");
        Assert.Equal("50–70 %", warning.TargetText);
        Assert.Equal("Warning bound", warning.BoundLabel);
        Assert.Equal("%RH", dash.ActiveAlerts[1].Unit);
        Assert.Equal("80 %", warning.BoundText);
        Assert.Equal("81 %", warning.ValueText);
        Assert.Equal("Humidity high", warning.Title);
        Assert.Equal("Above warning 80 % for 40 min", warning.Detail);
    }

    [Fact]
    public void Pump_chip_reads_cycle_and_keeps_working_when_cycle_is_absent()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var dash = DesignDashboard.Home(now);
        var chrome = new TopBarViewModel();
        var home = new HomeViewModel();
        var controls = new ControlsViewModel(chrome);
        ScreenMapper.ApplyDashboard(dash, home, controls, new AlarmsViewModel(chrome), chrome, new SystemViewModel(), new ProfileEditorViewModel());
        Assert.Equal("Next 3:00", home.Pumps.StateText);
        Assert.Equal("Next 3:00", controls.Pumps.StateText);

        var pump = dash.Actuators.Single(item => item.Kind == "pump");
        pump.Cycle = null;
        pump.Timer = null;
        pump.Reason = "Schedule · AUTO";
        ScreenMapper.ApplyActuatorPayload(pump, home, controls);
        Assert.Equal("Schedule · AUTO", home.Pumps.StateText);
        Assert.Equal("Schedule · AUTO", controls.Pumps.StateText);

        pump.Timer = new TimerDto { Kind = "cycle", Phase = "off", PhaseRemainingSeconds = 90, RemainingSeconds = 90 };
        ScreenMapper.ApplyActuatorPayload(pump, home, controls);
        Assert.Equal("Next 1:30", home.Pumps.StateText);

        pump.Cycle = new ActuatorCycleDto
        {
            Phase = "off",
            RemainingSeconds = 193,
            NextChangeAt = now.AddSeconds(193)
        };
        pump.Timer.RemainingSeconds = 90;
        ScreenMapper.ApplyActuatorPayload(pump, home, controls);
        Assert.Equal("Next 3:13", home.Pumps.StateText);
        Assert.Equal("Next 3:13", controls.Pumps.StateText);
    }

    [Fact]
    public void Trends_prefer_today_fields_and_fall_back_to_the_summary()
    {
        var trends = new TrendsViewModel(new TopBarViewModel());
        var history = new HistoryResponse
        {
            Metric = "humidity",
            Range = "24h",
            Day = "rolling",
            SensorInstalled = true,
            Summary = new HistorySummary
            {
                Now = 81,
                Min = 40,
                Max = 90,
                TodayMin = 58,
                TodayMax = 82,
                TimeInTargetHours = 17,
                TotalHours = 24
            }
        };
        ScreenMapper.ApplyHistory(history, trends);
        Assert.Equal("81", trends.NowText);
        Assert.Equal("58 / 82 %", trends.MinMaxText);
        Assert.Equal("17 of 24 h", trends.TimeInTargetText);

        history.Summary.Now = 70;
        history.Summary.TodayMin = null;
        history.Summary.TodayMax = null;
        history.Summary.TotalHours = null;
        ScreenMapper.ApplyHistory(history, trends);
        Assert.Equal("70", trends.NowText);
        Assert.Equal("40 / 90 %", trends.MinMaxText);
        Assert.Equal("17 of 24 h", trends.TimeInTargetText);
    }

    [Fact]
    public void Dli_missing_from_both_documents_stays_not_installed()
    {
        var home = new HomeViewModel();
        var trends = new TrendsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyDliInventory([], home, trends);
        Assert.False(home.Dli.IsInstalled);
        Assert.Equal("Not installed", home.Dli.SecondaryCaption);
        Assert.Equal("Not installed", trends.DliText);

        ScreenMapper.ApplyDliInventory([new MetricInventoryDto { Metric = "dli", Installed = false }], home, trends);
        Assert.False(home.Dli.IsInstalled);
    }

    [Fact]
    public void Calibration_without_a_record_is_neutral_and_due_soon_matches_due()
    {
        var view = new CalibrationViewModel(new TopBarViewModel());
        ScreenMapper.ApplyCalibrations([], view);
        var probe = view.Probes[0];
        Assert.Equal("Not calibrated yet", probe.DueText);
        Assert.Equal("", probe.CalibratedText);
        Assert.False(probe.DueSoon);

        var performed = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var due = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        ScreenMapper.ApplyCalibrations(
            [new CalibrationRecordDto { Metric = "ph", DueState = "dueSoon", PerformedUtc = performed, NextDueUtc = due }],
            view);
        var soon = probe.DueText;
        Assert.True(probe.DueSoon);
        Assert.Equal("Calibrated Nov 20", probe.CalibratedText);

        ScreenMapper.ApplyCalibrations(
            [new CalibrationRecordDto { Metric = "ph", DueState = "due", PerformedUtc = performed, NextDueUtc = due }],
            view);
        Assert.Equal(soon, probe.DueText);
        Assert.True(probe.DueSoon);

        ScreenMapper.ApplyCalibrations(
            [new CalibrationRecordDto { Metric = "ph", DueState = "overdue", PerformedUtc = performed, NextDueUtc = due.AddDays(-30) }],
            view);
        Assert.Equal("Overdue", probe.DueText);
        Assert.True(probe.DueSoon);

        ScreenMapper.ApplyCalibrations(
            [new CalibrationRecordDto { Metric = "ph", DueState = "ok", PerformedUtc = performed }],
            view);
        Assert.Equal("Up to date", probe.DueText);
        Assert.False(probe.DueSoon);
    }

    [Fact]
    public void Wizard_session_binds_the_stability_object_and_step_name()
    {
        var wizard = new CalibrationWizardViewModel();
        Assert.False(wizard.DosingPaused);
        Assert.Equal("Step 3 of 5 · Low point 4.00", wizard.StepCaption);
        Assert.True(wizard.CanGoBack);

        ScreenMapper.ApplySession(new CalibrationSessionDto
        {
            Status = "inProgress",
            Step = 3,
            StepCount = 5,
            StepKind = "low",
            StepName = "Low 4.00",
            Standard = 4,
            CanCapture = true,
            CanSkip = false,
            HighSkipped = false,
            PerformedBy = "sam",
            DosingPaused = true,
            Stability = new CalibrationStabilityDto
            {
                Stable = true,
                ReadyToCapture = true,
                Label = "Stable · ready to capture",
                Drift = 0.01,
                DriftUnit = "pH",
                WindowSeconds = 60,
                SampleCount = 3,
                MinimumSamples = 3,
                MaxDrift = 0.02,
                Rule = "Stable when at least 3 valid pH samples in the last 60 seconds differ by at most 0.02 pH."
            }
        }, wizard);
        Assert.Equal("Step 3 of 5 · Low 4.00", wizard.StepCaption);
        Assert.Equal("Step 3 · Low 4.00", wizard.StepTitle);
        Assert.True(wizard.IsStable);
        Assert.Equal("Stable · ready to capture", wizard.Stability);
        Assert.Equal("Drift 0.01 pH over 60 s", wizard.Drift);
        Assert.True(wizard.DosingPaused);
        Assert.True(wizard.CanCapture);
        Assert.False(wizard.CanSkip);
        Assert.False(wizard.CanGoBack);
        Assert.Equal("Capture point", wizard.CaptureLabel);

        ScreenMapper.ApplyDosing(new DosingStatusDto { CalibrationPaused = false }, wizard);
        Assert.True(wizard.DosingPaused);
        ScreenMapper.ApplySession(new CalibrationSessionDto
        {
            Status = "inProgress",
            Step = 4,
            StepCount = 5,
            StepKind = "high",
            StepName = "High 10.00",
            CanSkip = true,
            DosingPaused = false
        }, wizard);
        ScreenMapper.ApplyDosing(new DosingStatusDto { CalibrationPaused = true, CalibrationPauseReason = "calibration" }, wizard);
        Assert.True(wizard.DosingPaused);
        Assert.True(wizard.CanSkip);
        Assert.False(wizard.IsStable);
        Assert.Equal("", wizard.Drift);
        Assert.Equal("Step 4 of 5 · High 10.00", wizard.StepCaption);
    }

    [Fact]
    public void Uptime_prefers_host_uptime_and_uses_neutral_labels()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var status = DesignDashboard.SystemOk(now);
        var system = new SystemViewModel();
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.Equal(SystemFormat.Uptime(status.HostUptimeSeconds), system.ServerUptimeText);
        Assert.NotEqual(SystemFormat.Uptime(status.ServerUptimeSeconds), system.ServerUptimeText);
        Assert.Contains("up 4 h", system.UptimeSub, StringComparison.Ordinal);
        Assert.Contains(system.DetailRows, row => row.Label == "Host uptime");
        Assert.Equal("6 %", system.SumCpuLoad);
        Assert.Equal("29 %", system.SumMemory);
        Assert.Equal("2 MB", system.SumDatabase);
        Assert.Equal("192.168.1.50", system.NetworkIpText.Replace("IP ", "", StringComparison.Ordinal));
        Assert.Equal("v4.0.0", system.VersionText);
        Assert.Equal("2 active", system.AlertCountText);

        status.HostMetricsCollectedUtc = now.AddMinutes(-1).UtcDateTime;
        status.HostMetricsStale = false;
        status.PiModel = "Raspberry Pi";
        status.OsVersion = "Linux";
        status.FanRpm = 1200;
        status.SupplyVolts = 5.1;
        status.ThrottledFlags = "0x0";
        status.Time = new SystemTimeDto
        {
            ServerUtc = now,
            TimeZoneId = "America/Chicago",
            UtcOffsetSeconds = -21600,
            NtpEnabled = true,
            NtpSynced = true,
            TimeSource = "ntp"
        };
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        string[] allDetailTiles =
        [
            "System health", "Health reasons", "Status update", "Network version", "Server started", "Server uptime",
            "Hostname", "Host uptime", "IP addresses", "Wi-Fi network", "Wi-Fi signal", "CPU temperature",
            "CPU throttled", "Undervoltage now", "Undervoltage since boot", "CPU load", "1-minute load",
            "Memory used", "Memory total", "Disk free", "Disk used", "Filesystem read-only", "Host metrics collected",
            "Host metrics stale", "Device model", "Operating system", "Fan speed", "Supply voltage", "Throttle flags",
            "Database size", "Clock synchronized", "Clock (NTP)", "Time settings", "Last sensor reading", "Active alerts",
            "Device · Garden Sensor", "Device · Garden Relays", "Service · polling", "Service · aggregation",
            "Service · scheduler", "Service · automation", "Service · timers"
        ];
        Assert.All(allDetailTiles, label => Assert.Contains(system.DetailRows, row => row.Label == label));
        Assert.Equal(6, system.SystemTiles.Count);
        Assert.Contains(system.SystemTiles, tile => tile.Title == "CPU:" && tile.Rows.Any(row => row.Label == "Temperature" && row.Value == "118.0 °F"));
        var cpuTile = Assert.Single(system.SystemTiles, tile => tile.Title == "CPU:");
        Assert.DoesNotContain(cpuTile.Rows, row => row.Label is "Flags" or "Throttled");
        var alertHistoryTile = Assert.Single(system.SystemTiles, tile => tile.Title == "ALERT HISTORY:");
        Assert.True(alertHistoryTile.IsAlertHistory);
        Assert.False(alertHistoryTile.HasAlertHistory);
        var networkServerTile = Assert.Single(system.SystemTiles, tile => tile.Title == "NETWORK / SERVER:");
        Assert.Contains(networkServerTile.Rows, row => row.Label == "Addresses" && row.Value == "192.168.1.50");
        Assert.Contains(networkServerTile.Rows, row => row.Label == "System time" && row.Value == system.SystemTimeSummary);
        Assert.Contains(networkServerTile.Rows, row => row.IsServerStatus && row.IsServerOnline && row.Value == "Online");
        Assert.Contains(networkServerTile.Rows, row => row.Label == "Started" && !row.Value.Contains("raspberrypi", StringComparison.Ordinal));
        Assert.DoesNotContain(networkServerTile.Rows, row => row.Label is "Version" or "Clock" or "Services");
        var systemTile = Assert.Single(system.SystemTiles, tile => tile.Title == "SYSTEM:");
        Assert.Contains(systemTile.Rows, row => row.Label == "Version" && row.Value == "v4.0.0");
        Assert.DoesNotContain(systemTile.Rows, row => row.Label == "Devices");
        var databaseHistory = Enumerable.Range(1, 12).Select(index => new AlertDto
        {
            Id = index,
            Severity = "warning",
            Category = "crop",
            Message = $"Alert {index}",
            CreatedAt = now.AddMinutes(-index),
            AcknowledgedAt = now.AddMinutes(-index + 1),
            Active = false
        }).Append(new AlertDto
        {
            Id = 13,
            Severity = "warning",
            Category = "crop",
            Message = "Unacknowledged cleared alert",
            CreatedAt = now,
            Active = false
        });
        system.SetRecentAlertHistory(ScreenMapper.MapAcknowledgedAlertHistory(databaseHistory));
        Assert.Equal(10, system.RecentAlertHistory.Count);
        Assert.Equal("Alert 1", alertHistoryTile.AlertHistory[0].Title);
        Assert.Equal("Alert 10", alertHistoryTile.AlertHistory[9].Title);
        Assert.Equal(now.AddMinutes(-1).ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture), alertHistoryTile.AlertHistory[0].DateTimeText);
        Assert.DoesNotContain(system.RecentAlertHistory, row => row.Title == "Unacknowledged cleared alert");
        Assert.True(alertHistoryTile.HasAlertHistory);
        Assert.Equal("NETWORK / SERVER:", system.SystemTiles[^1].Title);

        status.ClockSynced = false;
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.DoesNotContain(system.SystemTiles.Single(tile => tile.Title == "NETWORK / SERVER:").Rows, row => row.Label == "Clock");

        status.HostUptimeSeconds = null;
        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);
        Assert.Equal(SystemFormat.Uptime(status.ServerUptimeSeconds), system.ServerUptimeText);
        Assert.Equal("Uptime", system.UptimeSub);
        Assert.Contains(system.DetailRows, row => row.Label == "Host uptime");
        Assert.Contains(system.DetailRows, row => row.Label == "Server uptime");
    }

    [Fact]
    public void System_health_warning_is_shown_in_the_alerts_panel()
    {
        var now = new DateTimeOffset(2026, 12, 16, 21, 27, 0, TimeSpan.Zero);
        var status = DesignDashboard.SystemOk(now);
        status.OverallHealth = "warning";
        status.HealthReasons = [];
        status.ActiveAlertCount = 0;
        var system = new SystemViewModel();

        system.Apply(status, SystemLinkState.Live, now.UtcDateTime, now.UtcDateTime);

        Assert.Equal("1 condition", system.AlertCountText);
        Assert.Equal("System reports warning health.", system.AlertDetails);
    }

    [Fact]
    public async Task Profile_alarm_lines_refresh_from_the_reloaded_profile()
    {
        var api = new MockHydroponicsApi();
        var before = await api.GetProfileAsync(CancellationToken.None);
        var row = before.Setpoints.Single(item => item.Key == "air_temp_day_c");
        Assert.True(string.IsNullOrWhiteSpace(row.AlarmWhenWarning));
        var editor = new ProfileEditorViewModel();
        ScreenMapper.ApplyProfile(before, editor, row.Key);
        Assert.Contains("°F", editor.SelectedWarnAlarmText, StringComparison.Ordinal);

        await api.SaveProfileSetpointsAsync(new SetpointWriteRequest
        {
            Setpoints =
            [
                new SetpointWrite
                {
                    Key = row.Key,
                    Target = row.Target,
                    RangeLow = row.RangeLow,
                    RangeHigh = row.RangeHigh,
                    WarnLow = 16,
                    WarnHigh = 26,
                    CritLow = row.CritLow,
                    CritHigh = row.CritHigh,
                    Hysteresis = row.Hysteresis,
                    PersistenceSeconds = row.PersistenceSeconds,
                    CriticalPersistenceSeconds = row.CriticalPersistenceSeconds
                }
            ]
        }, CancellationToken.None);

        var after = await api.GetProfileAsync(CancellationToken.None);
        var updated = after.Setpoints.Single(item => item.Key == row.Key);
        Assert.Equal("value < 16 or value > 26", updated.AlarmWhenWarning);
        Assert.False(string.IsNullOrWhiteSpace(updated.AlarmWhenCritical));
        ScreenMapper.ApplyProfile(after, editor, row.Key);
        Assert.Equal(updated.AlarmWhenWarning, editor.SelectedWarnAlarmText);
        Assert.Equal(updated.AlarmWhenCritical, editor.SelectedCritAlarmText);
    }

    [Fact]
    public async Task Calibration_session_follows_prepare_mid_low_high_and_finish()
    {
        var api = new MockHydroponicsApi();
        Assert.Null(await api.GetCalibrationSessionAsync(CancellationToken.None));
        var dosing = await api.GetDosingAsync(CancellationToken.None);
        Assert.True(dosing.Locked);
        Assert.Equal("restart_until_probes_valid", dosing.LockReason);
        Assert.False(dosing.CalibrationPaused);
        Assert.Null(dosing.CalibrationPauseReason);

        var started = await api.StartCalibrationSessionAsync(new CalibrationSessionStartRequest { PerformedBy = "sam" }, CancellationToken.None);
        Assert.Equal("inProgress", started.Status);
        Assert.Equal(1, started.Step);
        Assert.Equal(5, started.StepCount);
        Assert.Equal("prepare", started.StepKind);
        Assert.Equal("Prepare", started.StepName);
        Assert.Null(started.Standard);
        Assert.False(started.CanCapture);
        Assert.False(started.CanSkip);
        Assert.False(started.HighSkipped);
        Assert.Equal("sam", started.PerformedBy);
        Assert.True(started.DosingPaused);
        Assert.Equal("ph", started.Metric);
        Assert.Equal("climate-01", started.NodeId);
        Assert.Equal("ezo-ph-01", started.SensorId);
        var waiting = started.Stability!;
        Assert.False(waiting.Stable);
        Assert.False(waiting.ReadyToCapture);
        Assert.Equal("Waiting for readings", waiting.Label);
        Assert.Null(waiting.Drift);
        Assert.Equal("pH", waiting.DriftUnit);
        Assert.Equal(60, waiting.WindowSeconds);
        Assert.Equal(0, waiting.SampleCount);
        Assert.Equal(3, waiting.MinimumSamples);
        Assert.Equal(0.02, waiting.MaxDrift);
        Assert.False(string.IsNullOrWhiteSpace(waiting.Rule));

        var again = await api.StartCalibrationSessionAsync(new CalibrationSessionStartRequest(), CancellationToken.None);
        Assert.Equal(started.Id, again.Id);
        Assert.Equal(1, again.Step);

        dosing = await api.GetDosingAsync(CancellationToken.None);
        Assert.True(dosing.CalibrationPaused);
        Assert.Equal("calibration", dosing.CalibrationPauseReason);
        Assert.NotNull(dosing.CalibrationPausedUtc);
        Assert.True(dosing.Locked);

        var skippedEarly = await Assert.ThrowsAsync<HydroponicsConflictException>(() => api.SkipCalibrationSessionAsync(CancellationToken.None));
        Assert.Equal("Only the optional high point can be skipped.", skippedEarly.Message);
        var finishedEarly = await Assert.ThrowsAsync<HydroponicsConflictException>(() => api.FinishCalibrationSessionAsync(CancellationToken.None));
        Assert.Equal("Finish is only available on the last step.", finishedEarly.Message);

        var mid = await api.AdvanceCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal("mid", mid.StepKind);
        Assert.Equal("Mid 7.00", mid.StepName);
        Assert.Equal(7, mid.Standard);
        Assert.True(mid.CanCapture);
        Assert.False(mid.CanSkip);
        Assert.Empty(await api.GetCalibrationsAsync(CancellationToken.None));

        var low = await api.AdvanceCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal(3, low.Step);
        Assert.Equal("low", low.StepKind);
        Assert.Equal("Low 4.00", low.StepName);
        Assert.Equal(4, low.Standard);
        var records = await api.GetCalibrationsAsync(CancellationToken.None);
        var logged = Assert.Single(records);
        Assert.Equal("mid", logged.Kind);
        Assert.Equal("logged", logged.Result);
        Assert.Equal("ok", logged.DueState);
        Assert.Equal("{\"standard\":7}", logged.PointsJson);
        Assert.Contains("does not send a probe command", logged.Notes, StringComparison.Ordinal);

        var high = await api.AdvanceCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal("high", high.StepKind);
        Assert.Equal("High 10.00", high.StepName);
        Assert.Equal(10, high.Standard);
        Assert.True(high.CanSkip);
        Assert.Equal(2, (await api.GetCalibrationsAsync(CancellationToken.None)).Count);

        var finish = await api.SkipCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal("finish", finish.StepKind);
        Assert.Equal("Finish", finish.StepName);
        Assert.True(finish.HighSkipped);
        Assert.False(finish.CanCapture);
        Assert.False(finish.CanSkip);
        Assert.Equal(2, (await api.GetCalibrationsAsync(CancellationToken.None)).Count);

        var advancedFinish = await Assert.ThrowsAsync<HydroponicsConflictException>(() => api.AdvanceCalibrationSessionAsync(CancellationToken.None));
        Assert.Equal("The finish step is completed with POST /api/calibration-wizard/session/finish.", advancedFinish.Message);

        var done = await api.FinishCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal("finished", done.Status);
        Assert.False(done.DosingPaused);
        Assert.NotNull(done.FinishedUtc);
        Assert.Null(await api.GetCalibrationSessionAsync(CancellationToken.None));
        dosing = await api.GetDosingAsync(CancellationToken.None);
        Assert.False(dosing.CalibrationPaused);
        Assert.True(dosing.Locked);

        var restarted = await api.StartCalibrationSessionAsync(new CalibrationSessionStartRequest { PerformedBy = "sam" }, CancellationToken.None);
        Assert.Equal(1, restarted.Step);
        Assert.NotEqual(done.Id, restarted.Id);
        var cancelled = await api.CancelCalibrationSessionAsync(CancellationToken.None);
        Assert.Equal("cancelled", cancelled.Status);
        Assert.False(cancelled.DosingPaused);
        Assert.Null(await api.GetCalibrationSessionAsync(CancellationToken.None));
        Assert.False((await api.GetDosingAsync(CancellationToken.None)).CalibrationPaused);
    }

    [Fact]
    public void Session_and_summary_json_use_the_contract_names()
    {
        const string sessionJson = """
            {
              "id": "11111111-1111-4111-8111-111111111111",
              "metric": "ph",
              "nodeId": "climate-01",
              "sensorId": "ezo-ph-01",
              "status": "inProgress",
              "step": 2,
              "stepCount": 5,
              "stepKind": "mid",
              "stepName": "Mid 7.00",
              "standard": 7,
              "canCapture": true,
              "canSkip": false,
              "highSkipped": false,
              "performedBy": "sam",
              "dosingPaused": true,
              "stability": {
                "stable": true,
                "readyToCapture": true,
                "label": "Stable · ready to capture",
                "drift": 0.01,
                "driftUnit": "pH",
                "windowSeconds": 60,
                "sampleCount": 3,
                "minimumSamples": 3,
                "maxDrift": 0.02,
                "rule": "Stable when at least 3 valid pH samples in the last 60 seconds differ by at most 0.02 pH."
              }
            }
            """;
        var session = JsonSerializer.Deserialize(sessionJson, HydroponicsJsonContext.Default.CalibrationSessionDto)!;
        Assert.Equal("mid", session.StepKind);
        Assert.Equal(7, session.Standard);
        Assert.True(session.DosingPaused);
        Assert.True(session.Stability!.ReadyToCapture);
        Assert.Equal(0.01, session.Stability.Drift);
        Assert.Equal(60, session.Stability.WindowSeconds);
        var written = JsonSerializer.Serialize(session, HydroponicsJsonContext.Default.CalibrationSessionDto);
        Assert.Contains("\"stepKind\":\"mid\"", written, StringComparison.Ordinal);
        Assert.Contains("\"dosingPaused\":true", written, StringComparison.Ordinal);
        Assert.Contains("\"readyToCapture\":true", written, StringComparison.Ordinal);

        const string summaryJson = """
            {"now":null,"min":null,"max":null,"average":null,"timeInTargetHours":0,"totalHours":24,"todayMin":null,"todayMax":null,"hoursOutOfRange":0}
            """;
        var summary = JsonSerializer.Deserialize(summaryJson, HydroponicsJsonContext.Default.HistorySummary)!;
        Assert.Null(summary.Now);
        Assert.Equal(24, summary.TotalHours);
        Assert.Null(summary.TodayMin);
        Assert.Null(summary.TodayMax);

        const string dosingJson = """
            {"locked":true,"lockReason":"restart_until_probes_valid","startedCount":0,"completedCount":0,"abortedCount":0,"calibrationPaused":false,"calibrationPauseReason":null,"calibrationPausedUtc":null}
            """;
        var dosing = JsonSerializer.Deserialize(dosingJson, HydroponicsJsonContext.Default.DosingStatusDto)!;
        Assert.True(dosing.Locked);
        Assert.False(dosing.CalibrationPaused);

        const string actuatorJson = """
            {
              "id": "66666666-6666-4666-8666-666666666666",
              "kind": "pump",
              "name": "Irrigation pump",
              "on": false,
              "mode": "auto",
              "timer": {"kind":"cycle","remainingSeconds":90,"phase":"off","phaseRemainingSeconds":90,"enabled":true},
              "cycle": {"phase":"off","remainingSeconds":193,"nextChangeAt":"2026-12-17T00:24:00Z"}
            }
            """;
        var actuator = JsonSerializer.Deserialize(actuatorJson, HydroponicsJsonContext.Default.ActuatorDto)!;
        Assert.Equal("off", actuator.Cycle!.Phase);
        Assert.Equal(193, actuator.Cycle.RemainingSeconds);
        Assert.Equal("cycle", actuator.Timer!.Kind);
        Assert.Equal(90, actuator.Timer.RemainingSeconds);
        var home = new HomeViewModel();
        var controls = new ControlsViewModel(new TopBarViewModel());
        ScreenMapper.ApplyActuatorPayload(actuator, home, controls);
        Assert.Equal("Next 3:13", home.Pumps.StateText);
        Assert.Equal("Next 3:13", controls.Pumps.StateText);
    }

    [Fact]
    public void Dashboard_accepts_fractional_alert_durations_and_reads_climate()
    {
        const string json = """
            {
              "generatedAt": "2026-12-18T02:52:19.553Z",
              "metrics": [
                {"metric":"temperature","installed":true,"value":23.72222222222222,"unit":"C","status":"ok"},
                {"metric":"humidity","installed":true,"value":29.4,"unit":"%","status":"critical","direction":"low"}
              ],
              "activeAlerts": [
                {"id":1,"severity":"critical","category":"crop","message":"Humidity low","active":true,"createdAt":"2026-12-18T02:40:51.677Z","durationSeconds":687.8762629},
                {"id":2,"severity":"critical","category":"crop","message":"VPD high","active":true,"createdAt":"2026-12-18T02:35:51.676Z","durationSeconds":987.876844},
                {"id":3,"severity":"sensorFault","category":"sensorFault","message":"pH probe not responding","active":true,"createdAt":"2026-12-18T02:30:46.692Z","durationSeconds":1292.8613183},
                {"id":4,"severity":"warning","category":"crop","message":"Whole seconds","active":true,"createdAt":"2026-12-18T02:40:00Z","durationSeconds":120},
                {"id":5,"severity":"info","category":"crop","message":"No duration","active":true,"createdAt":"2026-12-18T02:40:00Z","durationSeconds":null}
              ]
            }
            """;

        var dash = JsonSerializer.Deserialize(json, HydroponicsJsonContext.Default.DashboardResponse);
        Assert.NotNull(dash);
        Assert.Equal(23.72222222222222, dash.Metrics.Single(metric => metric.Metric == "temperature").Value);
        Assert.Equal(29.4, dash.Metrics.Single(metric => metric.Metric == "humidity").Value);
        Assert.Equal(687.8762629, dash.ActiveAlerts[0].DurationSeconds);
        Assert.Equal(987.876844, dash.ActiveAlerts[1].DurationSeconds);
        Assert.Equal(1292.8613183, dash.ActiveAlerts[2].DurationSeconds);
        Assert.Equal(120, dash.ActiveAlerts[3].DurationSeconds);
        Assert.Null(dash.ActiveAlerts[4].DurationSeconds);

        var home = Apply(dash);
        Assert.Equal("74.7", home.Temperature.ValueText);
        Assert.Equal("°F", home.Temperature.UnitText);
        Assert.True(home.Temperature.IsInstalled);
        Assert.Equal("29", home.Humidity.ValueText);
        Assert.Equal("%", home.Humidity.UnitText);
        Assert.True(home.Humidity.IsCritical);
    }

    private static HomeViewModel Apply(DashboardResponse dash)
    {
        var chrome = new TopBarViewModel();
        var home = new HomeViewModel();
        ScreenMapper.ApplyDashboard(
            dash,
            home,
            new ControlsViewModel(chrome),
            new AlarmsViewModel(chrome),
            chrome,
            new SystemViewModel(),
            new ProfileEditorViewModel());
        return home;
    }
}
