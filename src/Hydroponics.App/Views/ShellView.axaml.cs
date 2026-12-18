using Avalonia.Controls;
using Avalonia.Threading;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.Views;

public partial class ShellView : UserControl
{
    private readonly DispatcherTimer _clock;

    public ShellView()
    {
        InitializeComponent();
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => RefreshClock();
        DataContextChanged += (_, _) => RefreshClock();
        AttachedToVisualTree += (_, _) =>
        {
            RefreshClock();
            _clock.Start();
        };
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }

    private void RefreshClock()
    {
        if (DataContext is ShellViewModel shell)
            shell.RefreshClock(DateTimeOffset.Now);
    }
}
