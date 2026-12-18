using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;
using Hydroponics.Core.Actuation;

namespace Hydroponics.App.ViewModels;

public partial class DeviceCardViewModel : ObservableObject
{
    public ActuatorId Id { get; init; }
    public string Name { get; init; } = "";
    [ObservableProperty] private string _stateText = "Off";
    [ObservableProperty] private string _modeText = "AUTO";
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private bool _isManual;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _scheduleText = "On 6:00 AM – 10:00 PM daily";
    [ObservableProperty] private string _scheduleWindow = "ON 6:00 AM – 10:00 PM";
    [ObservableProperty] private int? _overrideMinutes;
    [ObservableProperty] private int? _remainingSeconds;
    [ObservableProperty] private bool _untilAuto;
    public string? ReturnAtText { get; set; }
}

public partial class StartupRowViewModel : ObservableObject
{
    public string Name { get; init; } = "";
    public string Glyph { get; init; } = "pump";
    public bool IsPump => Glyph == "pump";
    public bool IsLight => Glyph == "light";
    public bool IsFan => Glyph == "fan";
    public bool IsExhaust => Glyph == "exhaust";
    [ObservableProperty] private string _stateText = "Off";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private bool _isWarning;
    [ObservableProperty] private bool _isHeld;
}

public partial class ControlsViewModel : ObservableObject
{
    public ControlsViewModel(TopBarViewModel chrome)
    {
        Chrome = chrome;
        Lights = new DeviceCardViewModel { Id = ActuatorId.Lights, Name = "Lights" };
        Pumps = new DeviceCardViewModel { Id = ActuatorId.Pump, Name = "Pumps" };
        Fans = new DeviceCardViewModel { Id = ActuatorId.Fan, Name = "Fans", IsSelected = true };
        Exhaust = new DeviceCardViewModel { Id = ActuatorId.Exhaust, Name = "Exhaust" };
        Selected = Fans;
    }

    public INavigationService? Navigation { get; set; }

    public TopBarViewModel Chrome { get; }
    public DeviceCardViewModel Lights { get; }
    public DeviceCardViewModel Pumps { get; }
    public DeviceCardViewModel Fans { get; }
    public DeviceCardViewModel Exhaust { get; }
    public ObservableCollection<StartupRowViewModel> StartupRows { get; } = new();

    [ObservableProperty] private DeviceCardViewModel? _selected;
    [ObservableProperty] private bool _isStartingUp;
    [ObservableProperty] private bool _pumpHeldOff;
    [ObservableProperty] private string _bannerTitle = "";
    [ObservableProperty] private string _bannerDetail = "Dosing paused until sensors valid";
    [ObservableProperty] private bool _override30 = true;
    [ObservableProperty] private bool _override60;
    [ObservableProperty] private bool _overrideUntil;

    public bool ShowList => IsStartingUp || PumpHeldOff;
    public bool ShowDetail => !ShowList;
    public string SelectedTitle => Selected?.Name ?? "";
    public bool SelectedIsOn => Selected?.IsOn ?? false;
    public bool SelectedIsManual => Selected?.IsManual ?? false;
    public string PowerSentence
    {
        get
        {
            if (Selected is null)
                return "";
            var noun = Selected.Name == "Fans" ? "Fan" : Selected.Name;
            return Selected.IsOn ? $"{noun} is on" : $"{noun} is off";
        }
    }
    public string OverrideSentence => Selected switch
    {
        { IsManual: true, UntilAuto: true } => "Until Auto",
        { IsManual: true, RemainingSeconds: int seconds } => Selected?.ReturnAtText is { Length: > 0 } at
            ? $"Manual override · returns to Auto in {Math.Max(1, (int)Math.Ceiling(seconds / 60.0))} min ({at})"
            : $"Manual override · returns to Auto in {Math.Max(1, (int)Math.Ceiling(seconds / 60.0))} min",
        { IsManual: true } => "Manual override",
        _ => "Following the schedule"
    };
    public string ReturnAtSentence => Selected is { IsManual: true, ReturnAtText: { Length: > 0 } at }
        ? $"Back to Auto at {at}"
        : "";
    public string ScheduleText => Selected?.ScheduleText ?? "";
    public string ScheduleWindow => Selected?.ScheduleWindow ?? "";

    public Func<ActuatorId, string, Task>? Send { get; set; }

    partial void OnIsStartingUpChanged(bool value) => NotifyMode();
    partial void OnPumpHeldOffChanged(bool value) => NotifyMode();
    partial void OnSelectedChanged(DeviceCardViewModel? value)
    {
        foreach (var card in new[] { Lights, Pumps, Fans, Exhaust })
            card.IsSelected = card == value;
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(SelectedIsOn));
        OnPropertyChanged(nameof(SelectedIsManual));
        OnPropertyChanged(nameof(PowerSentence));
        OnPropertyChanged(nameof(OverrideSentence));
        OnPropertyChanged(nameof(ReturnAtSentence));
        OnPropertyChanged(nameof(ScheduleText));
        OnPropertyChanged(nameof(ScheduleWindow));
    }

    public void RefreshSelectionText()
    {
        OnPropertyChanged(nameof(SelectedIsOn));
        OnPropertyChanged(nameof(SelectedIsManual));
        OnPropertyChanged(nameof(PowerSentence));
        OnPropertyChanged(nameof(OverrideSentence));
        OnPropertyChanged(nameof(ReturnAtSentence));
    }

    private void NotifyMode()
    {
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(ShowDetail));
    }

    [RelayCommand] private void SelectDevice(string? name)
    {
        Selected = name switch
        {
            "Pumps" => Pumps,
            "Fans" => Fans,
            "Exhaust" => Exhaust,
            _ => Lights
        };
    }

    [RelayCommand] private void OpenProfiles() => Navigation?.Navigate(NavigationKeys.Profiles);
    [RelayCommand] private void OpenCalibration() => Navigation?.Navigate(NavigationKeys.Calibration);

    [RelayCommand] private Task Manual() => SendOr(Selected, "manual-30");
    [RelayCommand] private Task Auto() => SendOr(Selected, "auto");
    [RelayCommand] private Task TogglePower() => SendOr(Selected, SelectedIsOn ? "off" : "on");
    [RelayCommand] private Task Duration30() { Override30 = true; Override60 = false; OverrideUntil = false; return SendOr(Selected, "manual-30"); }
    [RelayCommand] private Task Duration60() { Override30 = false; Override60 = true; OverrideUntil = false; return SendOr(Selected, "manual-60"); }
    [RelayCommand] private Task DurationUntil() { Override30 = false; Override60 = false; OverrideUntil = true; return SendOr(Selected, "until-auto"); }
    [RelayCommand] private Task ReturnAuto() { Override30 = true; Override60 = false; OverrideUntil = false; return SendOr(Selected, "auto"); }
    [RelayCommand] private void EditSchedule() { }

    private Task SendOr(DeviceCardViewModel? card, string command) =>
        card is null || Send is null ? Task.CompletedTask : Send(card.Id, command);
}
