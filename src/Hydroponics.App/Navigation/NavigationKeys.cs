namespace Hydroponics.App.Navigation;

public static class NavigationKeys
{
    public const string Home = "home";
    public const string Trends = "trends";
    public const string Controls = "controls";
    public const string Video = "video";
    public const string Alarms = "alarms";
    public const string System = "system";
    public const string Profiles = "profiles";
    public const string Calibration = "calibration";
    public const string CalibrationWizard = "calibrationWizard";

    public static IReadOnlyList<string> All { get; } =
        [Home, Trends, Controls, Video, Alarms, System, Profiles, Calibration, CalibrationWizard];
}
