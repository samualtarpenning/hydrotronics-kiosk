using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace HydrotronicsKiosk.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (App.Windowed)
        {
            WindowState = WindowState.Normal;
            Width = 800;
            Height = 480;
            Position = new PixelPoint(0, 0);
        }
        else
        {
            WindowState = WindowState.FullScreen;
        }

        Dispatcher.UIThread.Post(() =>
        {
            var ready = Environment.GetEnvironmentVariable("HYDRO_READY_FILE");
            if (string.IsNullOrWhiteSpace(ready))
                return;

            try
            {
                File.WriteAllText(ready, "ok");
            }
            catch (IOException)
            {
            }
        }, DispatcherPriority.Background);
    }
}
