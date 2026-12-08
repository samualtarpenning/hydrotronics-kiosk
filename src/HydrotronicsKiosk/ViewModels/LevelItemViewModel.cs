using System.Windows.Input;
using HydrotronicsKiosk.Models;
using HydrotronicsKiosk.Mvvm;

namespace HydrotronicsKiosk.ViewModels;

public sealed class LevelItemViewModel : Observable
{
    private readonly Action<LevelItemViewModel> _open;
    private double _moisture;
    private string _moistureText = "0";
    private string _statusLine = "";
    private string _lastWateredLine = "";
    private string _bandText = "";
    private bool _lightOn;
    private bool _watering;
    private bool _isSelected;
    private bool _isDry;

    public LevelItemViewModel(PlantingLevel level, DateTimeOffset now, Action<LevelItemViewModel> open)
    {
        _open = open;
        Id = level.Id;
        Name = level.Name;
        Tier = level.Tier;
        TierText = level.Tier.ToString();
        OpenCommand = new RelayCommand(() => _open(this));
        Apply(level, now);
    }

    public string Id { get; }
    public string Name { get; }
    public int Tier { get; }
    public string TierText { get; }
    public ICommand OpenCommand { get; }

    public double Moisture
    {
        get => _moisture;
        private set => Set(ref _moisture, value);
    }

    public string MoistureText
    {
        get => _moistureText;
        private set => Set(ref _moistureText, value);
    }

    public string StatusLine
    {
        get => _statusLine;
        private set => Set(ref _statusLine, value);
    }

    public string LastWateredLine
    {
        get => _lastWateredLine;
        private set => Set(ref _lastWateredLine, value);
    }

    public string BandText
    {
        get => _bandText;
        private set => Set(ref _bandText, value);
    }

    public bool LightOn
    {
        get => _lightOn;
        private set
        {
            if (Set(ref _lightOn, value))
                Raise(nameof(LightLabel));
        }
    }

    public bool Watering
    {
        get => _watering;
        private set
        {
            if (Set(ref _watering, value))
                Raise(nameof(WaterLabel));
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public bool IsDry
    {
        get => _isDry;
        private set => Set(ref _isDry, value);
    }

    public string WaterLabel => Watering ? "Stop water" : "Water now";

    public string LightLabel => LightOn ? "Light on" : "Light off";

    public void Apply(PlantingLevel level, DateTimeOffset now)
    {
        Moisture = level.Moisture;
        MoistureText = Math.Round(level.Moisture).ToString("0");
        var ago = FormatAgo(now - level.LastWatered);
        Watering = level.Watering;
        LightOn = level.LightOn;
        IsDry = level.Moisture < 32;
        BandText = level.Moisture < 32 ? "Dry" : level.Moisture < 55 ? "Fair" : "Moist";
        StatusLine = level.Watering ? "Watering now" : $"Watered {ago}";
        LastWateredLine = level.Watering ? "Watering now" : $"Last watered {ago}";
    }

    private static string FormatAgo(TimeSpan delta)
    {
        if (delta < TimeSpan.FromMinutes(1))
            return "just now";
        if (delta < TimeSpan.FromHours(1))
            return $"{Math.Max(1, (int)delta.TotalMinutes)}m ago";
        if (delta < TimeSpan.FromDays(1))
            return $"{(int)delta.TotalHours}h ago";
        return $"{(int)delta.TotalDays}d ago";
    }
}
