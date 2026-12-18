using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Controls;
using Hydroponics.App.Navigation;
using Hydroponics.Core.Readings;

namespace Hydroponics.App.ViewModels;

public partial class TrendsViewModel : ObservableObject
{
    public TrendsViewModel(TopBarViewModel chrome) => Chrome = chrome;

    public INavigationService? Navigation { get; set; }

    public TopBarViewModel Chrome { get; }

    [ObservableProperty] private string _metricKey = "humidity";
    [ObservableProperty] private string _title = "Humidity · hourly averages";
    [ObservableProperty] private string _rangeKey = "24h";
    [ObservableProperty] private string _nowText = "—";
    [ObservableProperty] private string _nowUnit = "";
    [ObservableProperty] private string _minMaxText = "—";
    [ObservableProperty] private string _timeInTargetText = "—";
    [ObservableProperty] private string _dliText = "Not installed";
    [ObservableProperty] private bool _chartInstalled = true;
    [ObservableProperty] private string _emptyText = "";
    [ObservableProperty] private double _axisMin = 30;
    [ObservableProperty] private double _axisMax = 100;
    [ObservableProperty] private double _bandLow = 50;
    [ObservableProperty] private double _bandHigh = 70;
    [ObservableProperty] private double _warningHigh = 80;
    [ObservableProperty] private string _bandLabel = "Day target 50–70 %";
    [ObservableProperty] private string _warningLabel = "Day warning 80 %";
    [ObservableProperty] private string _nightLabel = "Night 70–88 %";

    public double[] Series { get; private set; } = [];
    public TrendPlot Plot { get; private set; } = TrendPlot.Empty;

    public event EventHandler? RangeChanged;

    public bool Is24h => RangeKey == "24h";
    public bool Is7d => RangeKey == "7d";
    public bool Is30d => RangeKey == "30d";
    public bool IsTemperature => MetricKey == "temperature";
    public bool IsHumidity => MetricKey == "humidity";
    public bool IsVpd => MetricKey == "vpd";
    public bool IsPh => MetricKey == "ph";
    public bool IsEc => MetricKey == "ec";
    public bool IsCo2 => MetricKey == "co2";
    public bool IsAirQuality => AirQualityReading.IsName(MetricKey);

    [ObservableProperty] private string _airNowText = "No signal";
    [ObservableProperty] private string _airVsText = "—";
    [ObservableProperty] private string _airRangeText = "—";
    [ObservableProperty] private string _airRawText = "—";
    [ObservableProperty] private bool _airNowAbove;
    [ObservableProperty] private bool _airNowMuted;
    [ObservableProperty] private bool _airNowOffline = true;
    [ObservableProperty] private bool _airHasUsual;
    public bool ShowAirMessage => IsAirQuality && Plot.Values.Length < 2;

    public void Show(string metricKey, string title, bool installed, string now, string unit, string minMax, string inTarget, TrendPlot plot)
    {
        MetricKey = metricKey;
        Title = title;
        ChartInstalled = installed;
        EmptyText = installed ? "" : "Not installed";
        Plot = plot;
        Series = plot.Values;
        AxisMin = plot.AxisMin;
        AxisMax = plot.AxisMax;
        BandLow = plot.DayLow;
        BandHigh = plot.DayHigh;
        WarningHigh = plot.Warning;
        NowText = now;
        NowUnit = unit;
        MinMaxText = minMax;
        TimeInTargetText = inTarget;
        BandLabel = plot.DayBandText;
        WarningLabel = plot.WarningText;
        NightLabel = plot.NightBandText;
        OnPropertyChanged(nameof(Series));
        OnPropertyChanged(nameof(Plot));
        OnPropertyChanged(nameof(IsTemperature));
        OnPropertyChanged(nameof(IsHumidity));
        OnPropertyChanged(nameof(IsVpd));
        OnPropertyChanged(nameof(IsPh));
        OnPropertyChanged(nameof(IsEc));
        OnPropertyChanged(nameof(IsCo2));
        OnPropertyChanged(nameof(IsAirQuality));
        OnPropertyChanged(nameof(ShowAirMessage));
        if (!IsAirQuality)
            AirHasUsual = false;
    }

    partial void OnRangeKeyChanged(string value)
    {
        OnPropertyChanged(nameof(Is24h));
        OnPropertyChanged(nameof(Is7d));
        OnPropertyChanged(nameof(Is30d));
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand] private void SelectMetric(string? key) => Navigation?.Navigate(NavigationKeys.Trends, key);
    [RelayCommand] private void SelectRange(string? key) => RangeKey = key ?? "24h";
    [RelayCommand] private void OpenCalibration() => Navigation?.Navigate(NavigationKeys.Calibration);
}
