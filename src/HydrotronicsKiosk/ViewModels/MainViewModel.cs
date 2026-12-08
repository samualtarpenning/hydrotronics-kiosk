using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Threading;
using HydrotronicsKiosk.Models;
using HydrotronicsKiosk.Mvvm;
using HydrotronicsKiosk.Services;

namespace HydrotronicsKiosk.ViewModels;

public sealed class MainViewModel : Observable, IDisposable
{
    private readonly IGardenClient _client;
    private string _view;
    private LevelItemViewModel? _selected;
    private string _clock = "";
    private string _pumpText = "Pump off";
    private double _reservoirPercent;
    private double _capacity = 18;

    public MainViewModel(IGardenClient client, string serverBaseUrl, string initialView)
    {
        _client = client;
        ServerBaseUrl = serverBaseUrl;
        _view = initialView is "home" or "level" or "system" ? initialView : "home";
        ShowHomeCommand = new RelayCommand(() => SetView("home"));
        ShowLevelCommand = new RelayCommand(() => SetView("level"));
        ShowSystemCommand = new RelayCommand(() => SetView("system"));
        WaterCommand = new RelayCommand(Water);
        ToggleLightCommand = new RelayCommand(ToggleLight);
        _client.SnapshotChanged += OnSnapshot;
        Apply(client.Current);
    }

    public ObservableCollection<LevelItemViewModel> Levels { get; } = new();

    public ObservableCollection<NodeItemViewModel> Nodes { get; } = new();

    public string ServerBaseUrl { get; }

    public ICommand ShowHomeCommand { get; }
    public ICommand ShowLevelCommand { get; }
    public ICommand ShowSystemCommand { get; }
    public ICommand WaterCommand { get; }
    public ICommand ToggleLightCommand { get; }

    public bool IsHome => _view == "home";
    public bool IsLevel => _view == "level";
    public bool IsSystem => _view == "system";

    public LevelItemViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!Set(ref _selected, value))
                return;

            foreach (var level in Levels)
                level.IsSelected = ReferenceEquals(level, value);

            Raise(nameof(Title));
        }
    }

    public string Kicker => _view == "level" ? "POCKET" : "NIGHT GARDEN";

    public string Title => _view switch
    {
        "level" => Selected?.Name ?? "Level",
        "system" => "System",
        _ => "Strawberry tower",
    };

    public string ClockText => _clock;

    public string HealthText
    {
        get
        {
            if (Levels.Count == 0)
                return "";
            var min = Levels.Min(level => level.Moisture);
            if (min < 32)
                return "Needs water";
            if (min < 55)
                return "Drying down";
            return "Holding well";
        }
    }

    public bool ShowHealthWarn => _view != "system" && Levels.Count > 0 && Levels.Min(level => level.Moisture) < 32;

    public string Aside => _view == "system" ? "Sample link" : HealthText;

    public IReadOnlyList<double> Pockets => Levels.Select(level => level.Moisture).ToArray();

    public double ReservoirPercent => _reservoirPercent;

    public string ReservoirPercentText => $"{Math.Round(_reservoirPercent):0}%";

    public string ReservoirVolumeText => $"{_reservoirPercent / 100d * _capacity:0.0} / {_capacity:0.0} L";

    public string PumpText => _pumpText;

    public void Dispose() => _client.SnapshotChanged -= OnSnapshot;

    private void OnSnapshot(object? sender, GardenSnapshot snapshot)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Apply(snapshot);
        else
            Dispatcher.UIThread.Post(() => Apply(snapshot));
    }

    private void Apply(GardenSnapshot snapshot)
    {
        if (Levels.Count == 0)
        {
            foreach (var level in snapshot.Levels)
                Levels.Add(new LevelItemViewModel(level, snapshot.ObservedAt, OpenLevel));
        }
        else
        {
            for (var i = 0; i < snapshot.Levels.Count && i < Levels.Count; i++)
                Levels[i].Apply(snapshot.Levels[i], snapshot.ObservedAt);
        }

        if (Nodes.Count == 0)
        {
            foreach (var node in snapshot.Nodes)
                Nodes.Add(new NodeItemViewModel(node));
        }
        else
        {
            for (var i = 0; i < snapshot.Nodes.Count && i < Nodes.Count; i++)
                Nodes[i].Apply(snapshot.Nodes[i]);
        }

        if (_selected is null && Levels.Count > 0)
            Selected = Levels.MinBy(level => level.Moisture);

        _reservoirPercent = snapshot.Reservoir.LevelPercent;
        _capacity = snapshot.Reservoir.CapacityLiters;
        _pumpText = snapshot.Reservoir.PumpOn
            ? $"Pump feeding {snapshot.Reservoir.PumpTargetName}"
            : "Pump off";
        _clock = snapshot.ObservedAt.ToLocalTime().ToString("HH:mm:ss");
        Raise(nameof(ClockText));
        Raise(nameof(HealthText));
        Raise(nameof(ShowHealthWarn));
        Raise(nameof(Aside));
        Raise(nameof(Pockets));
        Raise(nameof(ReservoirPercent));
        Raise(nameof(ReservoirPercentText));
        Raise(nameof(ReservoirVolumeText));
        Raise(nameof(PumpText));
    }

    private void OpenLevel(LevelItemViewModel level)
    {
        Selected = level;
        SetView("level");
    }

    private void SetView(string view)
    {
        if (_view == view)
            return;

        _view = view;
        Raise(nameof(IsHome));
        Raise(nameof(IsLevel));
        Raise(nameof(IsSystem));
        Raise(nameof(Kicker));
        Raise(nameof(Title));
        Raise(nameof(Aside));
        Raise(nameof(ShowHealthWarn));
    }

    private void Water()
    {
        if (Selected is null)
            return;

        if (Selected.Watering)
            _client.StopPump();
        else
            _client.WaterLevel(Selected.Id);
    }

    private void ToggleLight()
    {
        if (Selected is null)
            return;

        _client.SetLight(Selected.Id, !Selected.LightOn);
    }
}
