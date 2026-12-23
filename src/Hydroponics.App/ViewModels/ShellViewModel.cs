using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Hydroponics.App.Navigation;
using Hydroponics.App.Preferences;
using Hydroponics.App.Threading;
using Hydroponics.Core.Api;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Time;
using Hydroponics.Core.Units;

namespace Hydroponics.App.ViewModels;

public partial class ShellViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;
    private readonly IUiThread _ui;
    private readonly HomeViewModel _home;
    private readonly SystemViewModel _system;
    private readonly ProfileEditorViewModel _profiles;
    private readonly TopBarViewModel _chrome;
    private readonly VideoViewModel? _video;
    private readonly IServerClock _clock;
    private LiveConnectionState _connectionState;

    [ObservableProperty]
    private object _currentPage;

    [ObservableProperty]
    private string _connectionLabel;

    [ObservableProperty]
    private string _clockText;

    [ObservableProperty]
    private string _temperatureUnitLabel;

    public ShellViewModel(
        INavigationService navigation,
        ILiveConnection connection,
        IUnitPreferences units,
        IUiThread ui,
        HomeViewModel home,
        SystemViewModel system,
        ProfileEditorViewModel profiles,
        TopBarViewModel chrome,
        IServerClock? clock = null,
        VideoViewModel? video = null)
    {
        _navigation = navigation;
        _ui = ui;
        _home = home;
        _system = system;
        _profiles = profiles;
        _chrome = chrome;
        _video = video;
        _clock = clock ?? new ServerClock();
        _currentPage = navigation.CurrentPage;
        _temperatureUnitLabel = TemperatureConverter.Symbol(units.TemperatureUnit);
        _clockText = FormatClock(_clock.DisplayNow);
        _connectionState = connection.State;
        _connectionLabel = LabelFor(connection.State);

        navigation.Navigated += (_, _) => ui.Post(SyncNavigation);
        connection.StateChanged += (_, state) => ui.Post(() => ApplyConnection(state));
        _clock.Changed += (_, _) => ui.Post(RefreshClock);
    }

    public bool IsHomeSelected
    {
        get => _navigation.CurrentKey == NavigationKeys.Home;
        set { if (value) _navigation.Navigate(NavigationKeys.Home); }
    }

    public bool IsTrendsSelected
    {
        get => _navigation.CurrentKey == NavigationKeys.Trends;
        set { if (value) _navigation.Navigate(NavigationKeys.Trends); }
    }

    public bool IsControlsSelected
    {
        get => _navigation.CurrentKey == NavigationKeys.Controls;
        set { if (value) _navigation.Navigate(NavigationKeys.Controls); }
    }

    public bool IsAlarmsSelected
    {
        get => _navigation.CurrentKey == NavigationKeys.Alarms;
        set { if (value) _navigation.Navigate(NavigationKeys.Alarms); }
    }

    public bool IsConnected => _connectionState == LiveConnectionState.Connected;

    public bool IsConnecting => _connectionState == LiveConnectionState.Connecting;

    public bool IsReconnecting => _connectionState == LiveConnectionState.Reconnecting;

    public bool IsDisconnected => _connectionState == LiveConnectionState.Disconnected;

    public void RefreshClock()
    {
        var text = FormatClock(_clock.DisplayNow);
        ClockText = text;
        _home.ClockText = text;
        _system.ClockText = text;
        _profiles.ClockText = text;
        _chrome.ClockText = text;
        _system.RefreshDisplayedTime();
        _video?.Tick();
        if (_video is not null)
            _system.ApplyCameraDiagnostic(_video.CameraDiagnostic);
    }

    private void SyncNavigation()
    {
        CurrentPage = _navigation.CurrentPage;
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsTrendsSelected));
        OnPropertyChanged(nameof(IsControlsSelected));
        OnPropertyChanged(nameof(IsAlarmsSelected));
    }

    private void ApplyConnection(LiveConnectionState state)
    {
        _connectionState = state;
        ConnectionLabel = LabelFor(state);
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsConnecting));
        OnPropertyChanged(nameof(IsReconnecting));
        OnPropertyChanged(nameof(IsDisconnected));
    }

    private static string LabelFor(LiveConnectionState state) => state switch
    {
        LiveConnectionState.Connected => "Connected",
        LiveConnectionState.Connecting => "Connecting",
        LiveConnectionState.Reconnecting => "Reconnecting",
        _ => "Offline"
    };

    private static string FormatClock(DateTimeOffset local) =>
        local.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
