using Avalonia.Controls;
using Avalonia.Input;
using Hydroponics.App.ViewModels;

namespace Hydroponics.App.Views;

public partial class VideoView : UserControl
{
    public VideoView() => InitializeComponent();

    private void OnFullScreenPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is VideoViewModel vm)
            vm.ExitFullScreenCommand.Execute(null);
    }
}
