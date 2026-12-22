using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;

namespace Hydroponics.App.ViewModels;

/// <summary>Shared 64 px tab bar state. Each screen that is not a designer view binds its bar to this.</summary>
public partial class TopBarViewModel : ObservableObject
{
    public INavigationService? Navigation { get; set; }

    [ObservableProperty] private string _clockText = "";
    [ObservableProperty] private int _alarmCount;
    [ObservableProperty] private bool _hasAlarms;
    [ObservableProperty] private string _selectedKey = NavigationKeys.Home;
    [ObservableProperty] private string _trailingText = "";
    [ObservableProperty] private bool _showTrailing;
    [ObservableProperty] private bool _showBack;
    [ObservableProperty] private bool _trailingIsWarning;
    [ObservableProperty] private bool _trailingIsAccent;

    public bool TrailingIsNeutral => ShowTrailing && !TrailingIsWarning && !TrailingIsAccent;

    partial void OnShowTrailingChanged(bool value) => OnPropertyChanged(nameof(TrailingIsNeutral));
    partial void OnTrailingIsWarningChanged(bool value) => OnPropertyChanged(nameof(TrailingIsNeutral));
    partial void OnTrailingIsAccentChanged(bool value) => OnPropertyChanged(nameof(TrailingIsNeutral));

    public bool IsHomeSelected => SelectedKey == NavigationKeys.Home;
    public bool IsTrendsSelected => SelectedKey == NavigationKeys.Trends;
    public bool IsControlsSelected => SelectedKey == NavigationKeys.Controls;
    public bool IsVideoSelected => SelectedKey == NavigationKeys.Video;
    public bool IsAlarmsSelected => SelectedKey == NavigationKeys.Alarms;
    public bool IsSystemSelected => SelectedKey == NavigationKeys.System;

    partial void OnSelectedKeyChanged(string value)
    {
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsTrendsSelected));
        OnPropertyChanged(nameof(IsControlsSelected));
        OnPropertyChanged(nameof(IsVideoSelected));
        OnPropertyChanged(nameof(IsAlarmsSelected));
        OnPropertyChanged(nameof(IsSystemSelected));
    }

    [RelayCommand]
    private void Go(string? key)
    {
        if (!string.IsNullOrEmpty(key))
            Navigation?.Navigate(key);
    }
}
