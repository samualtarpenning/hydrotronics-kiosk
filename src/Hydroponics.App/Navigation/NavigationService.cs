namespace Hydroponics.App.Navigation;

public sealed class NavigationService : INavigationService
{
    private readonly Dictionary<string, object> _pages;

    public NavigationService(
        ViewModels.HomeViewModel home,
        ViewModels.TrendsViewModel trends,
        ViewModels.ControlsViewModel controls,
        ViewModels.VideoViewModel video,
        ViewModels.AlarmsViewModel alarms,
        ViewModels.SystemViewModel system,
        ViewModels.ProfileEditorViewModel profiles,
        ViewModels.CalibrationViewModel calibration,
        ViewModels.CalibrationWizardViewModel wizard,
        ViewModels.TopBarViewModel chrome)
    {
        home.Navigation = this;
        trends.Navigation = this;
        controls.Navigation = this;
        video.Navigation = this;
        system.Navigation = this;
        profiles.Navigation = this;
        calibration.Navigation = this;
        wizard.Navigation = this;
        chrome.Navigation = this;
        _pages = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [NavigationKeys.Home] = home,
            [NavigationKeys.Trends] = trends,
            [NavigationKeys.Controls] = controls,
            [NavigationKeys.Video] = video,
            [NavigationKeys.Alarms] = alarms,
            [NavigationKeys.System] = system,
            [NavigationKeys.Profiles] = profiles,
            [NavigationKeys.Calibration] = calibration,
            [NavigationKeys.CalibrationWizard] = wizard
        };
        CurrentKey = NavigationKeys.Home;
        CurrentPage = home;
    }

    public string CurrentKey { get; private set; }

    public object CurrentPage { get; private set; }

    public string? Argument { get; private set; }

    public IReadOnlyList<string> Keys => NavigationKeys.All;

    public event EventHandler? Navigated;

    public void Navigate(string key, string? argument = null)
    {
        if (!_pages.TryGetValue(key, out var page))
            throw new ArgumentException($"Unknown navigation key '{key}'.", nameof(key));

        Argument = argument;
        if (CurrentKey == key && argument is null)
            return;

        CurrentKey = key;
        CurrentPage = page;
        Navigated?.Invoke(this, EventArgs.Empty);
    }
}
