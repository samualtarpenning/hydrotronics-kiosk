namespace Hydroponics.ApiClient;

/// <summary>
/// Paths from the UI API contract. There is no /api/v1 prefix.
/// </summary>
public static class ApiRoutes
{
    public const string ContractVersion = "ui-v3";

    public const string Dashboard = "api/dashboard";
    public const string Metrics = "api/metrics";
    public const string CurrentReadings = "api/readings/current";
    public const string History = "api/history";
    public const string HistoryExport = "api/history/export.csv";
    public const string Actuators = "api/actuators";
    public const string Timers = "api/timers";
    public const string Schedules = "api/schedules";
    public const string Cycles = "api/cycles";
    public const string Alerts = "api/alerts";
    public const string Profile = "api/profile";
    public const string ProfileSetpoints = "api/profile/setpoints";
    public const string ProfileRestore = "api/profile/restore-defaults";
    public const string CalibrationWizard = "api/calibration-wizard";
    public const string CalibrationSession = "api/calibration-wizard/session";
    public const string CalibrationSessionAdvance = "api/calibration-wizard/session/advance";
    public const string CalibrationSessionSkip = "api/calibration-wizard/session/skip";
    public const string CalibrationSessionCancel = "api/calibration-wizard/session/cancel";
    public const string CalibrationSessionFinish = "api/calibration-wizard/session/finish";
    public const string Dosing = "api/dosing";
    public const string Calibrations = "api/calibrations";
    public const string Latches = "api/safety/latches";
    public const string SystemStatus = "api/system/status";
    public const string SystemTime = "api/system/time";
    public const string AcknowledgeAllAlerts = "api/alerts/acknowledge-all";
    public const string CameraConfig = "api/camera/config";
    public const string CameraStream = "api/camera/stream";
    public const string CameraSnapshot = "api/camera/snapshot";

    public static string ActuatorCommands(string actuator) => $"api/actuators/{actuator}/commands";

    public static string ActuatorOverride(string actuator) => $"api/actuators/{actuator}/override";

    public static string ActuatorTimer(string actuator) => $"api/actuators/{actuator}/timer";

    public static string ActuatorExtendTimer(string actuator) => $"api/actuators/{actuator}/timer/extend";

    public static string Schedule(string id) => $"api/schedules/{Uri.EscapeDataString(id)}";

    public static string Cycle(string id) => $"api/cycles/{Uri.EscapeDataString(id)}";

    public static string AcknowledgeAlert(string id) => $"api/alerts/{Uri.EscapeDataString(id)}/acknowledge";
}
