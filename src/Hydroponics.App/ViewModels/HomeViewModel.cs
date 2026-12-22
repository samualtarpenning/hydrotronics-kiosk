using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;
using Hydroponics.Core.Readings;

namespace Hydroponics.App.ViewModels;

/// <summary>One measured metric. Status is the alarm state from the controller:
/// OK (inside warning bounds), LOW/HIGH (warning), CRITICAL, FAULT (sensor fault, shown grey).</summary>
public partial class MetricViewModel : ObservableObject
{
    [ObservableProperty] private string _valueText = "--";
    [ObservableProperty] private string _unitText = "";
    [ObservableProperty] private string _targetText = "";
    [ObservableProperty] private string _subText = "";
    [ObservableProperty] private string _statusText = "OK";
    [ObservableProperty] private Geometry? _statusIcon;
    [ObservableProperty] private bool _isOk = true;
    [ObservableProperty] private bool _isWarning;
    [ObservableProperty] private bool _isCritical;
    [ObservableProperty] private bool _isOffline;

    // Target band bar: position of the reading, 0..1 across the bar.
    [ObservableProperty] private double _bandPosition = 0.5;
    // Which warning zone the reading sits in (tints that zone).
    [ObservableProperty] private bool _warningLowActive;
    [ObservableProperty] private bool _warningHighActive;

    // 14-day history strip: one letter per day, oldest first, today last.
    // G = within target, W = warning exceeded, C = critical exceeded, N = no data.
    [ObservableProperty] private string _dayHistory = "NNNNNNNNNNNNNN";
    [ObservableProperty] private double[] _historyValues = [];
    [ObservableProperty] private double? _historyAxisMin;
    [ObservableProperty] private double? _historyAxisMax;

    // Sensor installation (Samual: uninstalled sensors show "Not installed", not hidden).
    // Data-driven: set from the controller's sensor inventory; the tile goes live when a sensor is added.
    // Not installed is calm and muted, never counted in alarms or health, and distinct from a sensor fault.
    [ObservableProperty] private bool _isInstalled = true;
    public bool IsNotInstalled => !IsInstalled;
    public bool ShowOk => IsInstalled && IsOk;
    public bool ShowWarning => IsInstalled && IsWarning;
    public bool ShowCritical => IsInstalled && IsCritical;
    public bool ShowOffline => IsInstalled && IsOffline;
    public bool ShowBand => IsInstalled && !IsOffline;
    public string DisplayValueText => IsInstalled ? ValueText : "—";
    public string DisplayTargetText => IsInstalled ? TargetText : "";
    public string SecondaryCaption => IsInstalled && !string.IsNullOrWhiteSpace(ValueText) && ValueText != "--" ? ValueText : IsInstalled ? "—" : "Not installed";
    partial void OnIsInstalledChanged(bool value)
    {
        foreach (var n in new[] { nameof(IsNotInstalled), nameof(ShowOk), nameof(ShowWarning), nameof(ShowCritical), nameof(ShowOffline), nameof(ShowBand), nameof(DisplayValueText), nameof(DisplayTargetText), nameof(SecondaryCaption) })
            OnPropertyChanged(n);
    }
    partial void OnIsOkChanged(bool value) => OnPropertyChanged(nameof(ShowOk));
    partial void OnIsWarningChanged(bool value) => OnPropertyChanged(nameof(ShowWarning));
    partial void OnIsCriticalChanged(bool value) => OnPropertyChanged(nameof(ShowCritical));
    partial void OnIsOfflineChanged(bool value) { OnPropertyChanged(nameof(ShowOffline)); OnPropertyChanged(nameof(ShowBand)); }
    partial void OnValueTextChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayValueText));
        OnPropertyChanged(nameof(SecondaryCaption));
    }
    partial void OnTargetTextChanged(string value) => OnPropertyChanged(nameof(DisplayTargetText));
}

public partial class DeviceViewModel : ObservableObject
{
    [ObservableProperty] private string _stateText = "Off";
    [ObservableProperty] private string _modeText = "AUTO";
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private bool _isManual;
}

/// <summary>Home air-quality card. The number stays off this tile; Trends shows counts.</summary>
public partial class AirQualityTileViewModel : ObservableObject
{
    [ObservableProperty] private string _caption = "No signal";
    [ObservableProperty] private bool _isAbove;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private bool _isLearning;
    [ObservableProperty] private bool _isOffline = true;
    [ObservableProperty] private bool _showTrend;
    [ObservableProperty] private bool _showSeries;
    [ObservableProperty] private bool _showUsualLine;
    [ObservableProperty] private bool _showPlaceholder = true;
    [ObservableProperty] private double[] _spark = [];
    [ObservableProperty] private double _usual = double.NaN;

    public void Apply(AirQualityAssessment assessment)
    {
        Caption = assessment.Caption;
        IsAbove = assessment.Kind == AirQualityKind.Above;
        IsMuted = assessment.Kind is AirQualityKind.Warming or AirQualityKind.Learning;
        IsLearning = assessment.Kind == AirQualityKind.Learning;
        IsOffline = assessment.Kind == AirQualityKind.NoSignal;
        ShowSeries = assessment.ShowSpark;
        ShowUsualLine = assessment.ShowUsualLine;
        ShowPlaceholder = assessment.ShowPlaceholder;
        ShowTrend = assessment.ShowSpark || assessment.ShowPlaceholder;
        Spark = assessment.SparkCounts;
        Usual = assessment.UsualCounts ?? double.NaN;
    }
}

public partial class HomeViewModel : ObservableObject
{
    public MetricViewModel Temperature { get; } = new();
    public MetricViewModel Humidity { get; } = new();
    public MetricViewModel Vpd { get; } = new();
    public MetricViewModel Ph { get; } = new();
    public MetricViewModel Ec { get; } = new() { IsInstalled = false };
    public MetricViewModel Co2 { get; } = new() { IsInstalled = false };
    public MetricViewModel SolutionTemp { get; } = new() { IsInstalled = false };
    public MetricViewModel Reservoir { get; } = new() { IsInstalled = false };
    public MetricViewModel Dli { get; } = new() { IsInstalled = false };
    public MetricViewModel Do { get; } = new() { IsInstalled = false };
    public AirQualityTileViewModel Air { get; } = new();
    public DeviceViewModel Lights { get; } = new();
    public DeviceViewModel Pumps { get; } = new();
    public DeviceViewModel Fans { get; } = new();
    public DeviceViewModel Exhaust { get; } = new();
    [ObservableProperty] private string _clockText = "";
    [ObservableProperty] private string _stageText = "Fruiting";
    [ObservableProperty] private string _dayNightText = "Day";
    [ObservableProperty] private string _overallStatusText = "All systems normal";
    [ObservableProperty] private bool _isAllOk = true;
    [ObservableProperty] private bool _overallIsWarning;
    [ObservableProperty] private bool _overallIsCritical;
    [ObservableProperty] private bool _hasActiveAlarms;
    [ObservableProperty] private int _activeAlarmCount;
    [ObservableProperty] private bool _bannerIsWarning;
    [ObservableProperty] private bool _bannerIsCritical;
    [ObservableProperty] private bool _bannerIsFault;
    [ObservableProperty] private bool _bannerIsMaintenance;
    [ObservableProperty] private string _bannerTitle = "";
    [ObservableProperty] private string _bannerDetail = "";
    [ObservableProperty] private bool _hasMoreAlarms;
    [ObservableProperty] private string _moreAlarmsText = "";

    // Boot / startup (researcher, approved): circulation and aeration pumps restart automatically once the
    // controller is healthy; dosing stays off until probes and water level read valid; low-water or leak
    // cutoffs can block the pump restart.
    [ObservableProperty] private bool _isStartingUp;
    [ObservableProperty] private bool _pumpHeldOff;
    [ObservableProperty] private string _startupTitle = "Starting up";
    [ObservableProperty] private string _startupDetail = "Dosing paused until sensors valid";
    [ObservableProperty] private string _pumpHeldReason = "";
    /// <summary>Alarm banner shows only when there are alarms and the controller is not starting up.</summary>
    public bool ShowAlarmBanner => HasActiveAlarms && !IsStartingUp && !PumpHeldOff;
    public bool ShowStartupBanner => IsStartingUp && !PumpHeldOff;
    public bool ShowStartingStatus => IsStartingUp && !PumpHeldOff;
    public bool TopIsWarning => OverallIsWarning || PumpHeldOff;
    public string TopStatusText => PumpHeldOff ? "Pump held off" : IsStartingUp ? "Starting up" : OverallStatusText;
    partial void OnHasActiveAlarmsChanged(bool value) => OnPropertyChanged(nameof(ShowAlarmBanner));
    partial void OnIsStartingUpChanged(bool value) { OnPropertyChanged(nameof(ShowStartupBanner)); OnPropertyChanged(nameof(ShowAlarmBanner)); OnPropertyChanged(nameof(TopStatusText)); OnPropertyChanged(nameof(ShowStartingStatus)); OnPropertyChanged(nameof(TopIsWarning)); }
    partial void OnPumpHeldOffChanged(bool value) { OnPropertyChanged(nameof(ShowStartupBanner)); OnPropertyChanged(nameof(ShowAlarmBanner)); OnPropertyChanged(nameof(TopStatusText)); OnPropertyChanged(nameof(ShowStartingStatus)); OnPropertyChanged(nameof(TopIsWarning)); }
    partial void OnOverallStatusTextChanged(string value) => OnPropertyChanged(nameof(TopStatusText));
    partial void OnOverallIsWarningChanged(bool value) => OnPropertyChanged(nameof(TopIsWarning));

    /// <summary>Set by the host so the tab bar and banners move between screens.</summary>
    public INavigationService? Navigation { get; set; }

    [RelayCommand] private void NavigateTrends() => Navigation?.Navigate(NavigationKeys.Trends);
    [RelayCommand] private void NavigateControls() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void NavigateVideo() => Navigation?.Navigate(NavigationKeys.Video);
    [RelayCommand] private void NavigateAlarms() => Navigation?.Navigate(NavigationKeys.Alarms);
    [RelayCommand] private void OpenTrends(string? metric) => Navigation?.Navigate(NavigationKeys.Trends, metric);
    [RelayCommand] private void OpenStageProfiles() => Navigation?.Navigate(NavigationKeys.Profiles);
    [RelayCommand] private void NavigateSystem() => Navigation?.Navigate(NavigationKeys.System);
}
