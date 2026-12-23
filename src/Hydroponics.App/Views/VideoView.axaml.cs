using Avalonia.Controls;
using Avalonia.Input;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.Views;

public partial class VideoView : UserControl
{
    public VideoView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => Focus();
    }

    private void OnFullScreenPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is VideoViewModel vm)
            vm.ExitFullScreenCommand.Execute(null);
    }

    private void OnExitFullScreenPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is VideoViewModel vm)
            vm.ExitFullScreenCommand.Execute(null);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Back or Key.BrowserBack))
            return;
        if (DataContext is VideoViewModel vm && vm.IsFullScreen)
        {
            vm.ExitFullScreenCommand.Execute(null);
            e.Handled = true;
        }
    }
}
