using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;

namespace Hydroponics.App.ViewModels;

/// <summary>One editable threshold shown as a touch stepper.</summary>
public partial class StepperFieldViewModel : ObservableObject
{
    public string Label { get; set; } = "";
    public string Unit { get; set; } = "";
    public double Step { get; set; } = 1;
    public int Decimals { get; set; } = 0;
    public double DefaultValue { get; set; }
    [ObservableProperty] private double _value;
    [ObservableProperty] private bool _isEdited;

    /// <summary>True when this side has no bound (null in stage-profiles.json).</summary>
    [ObservableProperty] private bool _isUnbounded;
    partial void OnIsUnboundedChanged(bool value) => OnPropertyChanged(nameof(ValueText));

    public string ValueText => IsUnbounded ? "None" : Value.ToString("F" + Decimals, CultureInfo.InvariantCulture);

    public void Configure(string label, string unit, double step, int decimals, double? value)
    {
        Label = label;
        Unit = unit;
        Step = step;
        Decimals = decimals;
        IsUnbounded = value is null;
        var shown = value ?? 0;
        DefaultValue = shown;
        Value = shown;
        IsEdited = false;
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Unit));
        OnPropertyChanged(nameof(Step));
        OnPropertyChanged(nameof(Decimals));
    }

    partial void OnValueChanged(double value)
    {
        OnPropertyChanged(nameof(ValueText));
        IsEdited = System.Math.Abs(value - DefaultValue) > 1e-9;
    }

    [RelayCommand] private void Increment() => Value = System.Math.Round(Value + Step, 3);
    [RelayCommand] private void Decrement() => Value = System.Math.Round(Value - Step, 3);
}

/// <summary>A parameter in the stage profile list.</summary>
public partial class ProfileParamViewModel : ObservableObject
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Summary { get; init; } = "";
    /// <summary>source | source-adapted | derived | engineering judgment (from stage-profiles.json "basis").</summary>
    public string Basis { get; init; } = "source";
    public bool IsEj => Basis == "engineering judgment";
    public bool IsSource => !IsEj;
    public string BasisText => Basis switch
    {
        "engineering judgment" => "EJ",
        "derived" => "Derived",
        "source-adapted" => "Adapted",
        _ => "Source",
    };
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isEdited;
    /// <summary>Sensor installed? Uninstalled metrics keep their setpoints but are badged "Not installed · not enforced".</summary>
    [ObservableProperty] private bool _isInstalled = true;
    public bool IsNotInstalled => !IsInstalled;
    public bool HasTargets { get; init; } = true;
    public bool ShowSourceBadge => IsInstalled && HasTargets && IsSource;
    public bool ShowEjBadge => IsInstalled && HasTargets && IsEj;
    partial void OnIsInstalledChanged(bool value) { OnPropertyChanged(nameof(IsNotInstalled)); OnPropertyChanged(nameof(ShowSourceBadge)); OnPropertyChanged(nameof(ShowEjBadge)); }
}

public partial class ProfileEditorViewModel : ObservableObject
{
    public ObservableCollection<ProfileParamViewModel> Parameters { get; } = new();
    [ObservableProperty] private string _clockText = "9:27 PM";
    [ObservableProperty] private string _stageName = "Fruiting";
    [ObservableProperty] private string _selectedName = "";
    [ObservableProperty] private string _selectedApplies = "";
    [ObservableProperty] private string _selectedBasis = "source";
    [ObservableProperty] private string _selectedBasisNote = "";
    [ObservableProperty] private string _selectedSources = "";
    [ObservableProperty] private string _selectedDynamics = "";
    [ObservableProperty] private bool _selectedIsEj;
    [ObservableProperty] private bool _selectedIsSource = true;
    [ObservableProperty] private string _selectedBasisText = "Source";
    [ObservableProperty] private string _editedText = "";
    [ObservableProperty] private bool _hasEdits;
    [ObservableProperty] private bool _isPropagation;
    [ObservableProperty] private bool _isVegetative;
    [ObservableProperty] private bool _isFlowering;
    [ObservableProperty] private bool _isFruiting = true;
    [ObservableProperty] private bool _selectedNotInstalled;
    [ObservableProperty] private bool _selectedHasTargets = true;
    [ObservableProperty] private int _activeAlarmCount;
    [ObservableProperty] private bool _hasActiveAlarms;

    // Strict alarm conditions from stage-profiles.json "alarm_when" (a value exactly at a bound does not alarm),
    // e.g. "Alarm if < 400 or > 1200". CO2 low side carries the qualifier "(lights on only)".
    [ObservableProperty] private string _selectedWarnAlarmText = "";
    [ObservableProperty] private string _selectedCritAlarmText = "";

    public StepperFieldViewModel Target { get; } = new();
    public StepperFieldViewModel RangeLow { get; } = new();
    public StepperFieldViewModel RangeHigh { get; } = new();
    public StepperFieldViewModel WarnLow { get; } = new();
    public StepperFieldViewModel WarnHigh { get; } = new();
    public StepperFieldViewModel CritLow { get; } = new();
    public StepperFieldViewModel CritHigh { get; } = new();

    public INavigationService? Navigation { get; set; }

    public event EventHandler? SaveRequested;
    public event EventHandler? RestoreRequested;
    public event EventHandler<ProfileParamViewModel>? ParameterSelected;

    [RelayCommand] private void Back() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void NavigateHome() => Navigation?.Navigate(NavigationKeys.Home);
    [RelayCommand] private void NavigateTrends() => Navigation?.Navigate(NavigationKeys.Trends);
    [RelayCommand] private void NavigateControls() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void NavigateVideo() => Navigation?.Navigate(NavigationKeys.Video);
    [RelayCommand] private void NavigateAlarms() => Navigation?.Navigate(NavigationKeys.Alarms);
    [RelayCommand] private void NavigateSystem() => Navigation?.Navigate(NavigationKeys.System);
    [RelayCommand] private void Save() => SaveRequested?.Invoke(this, EventArgs.Empty);
    [RelayCommand] private void RestoreDefaults() => RestoreRequested?.Invoke(this, EventArgs.Empty);
    [RelayCommand] private void SelectParameter(ProfileParamViewModel? p)
    {
        if (p is not null)
            ParameterSelected?.Invoke(this, p);
    }
    [RelayCommand] private void ChangeStage() { }
}
