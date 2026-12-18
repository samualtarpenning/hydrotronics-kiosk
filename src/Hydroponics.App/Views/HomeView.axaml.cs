using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.Views;

public partial class HomeView : UserControl
{
    private static readonly string[] BandMetrics = { "Temperature", "Humidity", "Vpd", "Ph", "Ec", "Co2" };

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateBandMarkers();
        LayoutUpdated += (_, _) => UpdateBandMarkers();
        DataContextChanged += (_, _) => UpdateBandMarkers();
    }

    /// <summary>Places each target-band marker at MetricViewModel.BandPosition across its bar.</summary>
    private void UpdateBandMarkers()
    {
        if (DataContext is not HomeViewModel vm) return;
        foreach (var name in BandMetrics)
        {
            var canvas = this.FindControl<Canvas>("BandCanvas_" + name);
            var marker = this.FindControl<Avalonia.Controls.Shapes.Polygon>("BandMarker_" + name);
            if (canvas is null || marker is null || canvas.Bounds.Width <= 0) continue;
            var m = name switch
            {
                "Temperature" => vm.Temperature,
                "Humidity" => vm.Humidity,
                "Vpd" => vm.Vpd,
                "Ph" => vm.Ph,
                "Ec" => vm.Ec,
                _ => vm.Co2,
            };
            var x = Math.Clamp(m.BandPosition, 0, 1) * canvas.Bounds.Width - 5;
            if (Math.Abs(Canvas.GetLeft(marker) - x) > 0.1 || double.IsNaN(Canvas.GetLeft(marker)))
                Canvas.SetLeft(marker, x);
        }
    }
}
