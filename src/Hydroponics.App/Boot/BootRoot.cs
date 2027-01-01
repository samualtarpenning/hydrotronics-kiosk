using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Hydroponics.Core.Connection;

namespace Hydroponics.App.Boot;

/// <summary>
/// Branded startup view. The first frame is loading-000, the same pose Plymouth parks on.
/// The loading loop continues until Ready, which only this view plays.
/// </summary>
public sealed class BootRoot : Grid
{
    public static readonly TimeSpan MinimumVisible = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan LoadingSensorsHold = TimeSpan.FromMilliseconds(600);
    public static readonly TimeSpan UnreachableAfter = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan ReadySettle = TimeSpan.FromMilliseconds(900);
    public static readonly TimeSpan ReadyHold = TimeSpan.FromMilliseconds(1100);
    public static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(500);

    private static readonly IBrush VoidBrush = new SolidColorBrush(Color.Parse("#07090D"));
    private static readonly IBrush StatusBrush = new SolidColorBrush(Color.Parse("#9BA6B5"));
    private static readonly IBrush ReadyBrush = new SolidColorBrush(Color.Parse("#3DDC84"));
    private static readonly IBrush VersionBrush = new SolidColorBrush(Color.Parse("#5C6776"));
    private static readonly IBrush GreenBrush = new SolidColorBrush(Color.Parse("#30D158"));

    private readonly IBootProgress? _progress;
    private readonly Image _frameView;
    private readonly Border _statusCover;
    private readonly TextBlock _statusText;
    private readonly Border _versionCover;
    private readonly TextBlock _versionText;
    private readonly Ellipse _readyRing;
    private readonly Ellipse _ripple;
    private readonly Grid _splash;
    private DispatcherTimer? _timer;
    private readonly StopwatchClock _clock = new();
    private int _index = -1;
    private string _status = "Starting system";
    private DateTime? _loadingSensorsAt;
    private bool _readyStarted;
    private bool _finished;
    private Action? _onFinished;
    private Control? _shell;

    public BootRoot(IBootProgress? progress = null)
    {
        _progress = progress;
        Cursor = new Cursor(StandardCursorType.None);
        Background = VoidBrush;

        _frameView = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        RenderOptions.SetBitmapInterpolationMode(_frameView, BitmapInterpolationMode.None);

        _statusCover = Band(358, 40);
        _statusText = Label(364, 17, StatusBrush, FontWeight.Medium);
        _versionCover = Band(446, 28);
        _versionText = Label(452, 12, VersionBrush, FontWeight.Medium);
        _versionText.Text = "Hydrotronics";

        _readyRing = new Ellipse
        {
            Width = 192,
            Height = 192,
            Stroke = GreenBrush,
            StrokeThickness = 3,
            Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(400 - 96, 190 - 96, 0, 0),
            IsHitTestVisible = false
        };
        _ripple = new Ellipse
        {
            Width = 192,
            Height = 192,
            Stroke = GreenBrush,
            StrokeThickness = 1.5,
            Opacity = 0,
            RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = new ScaleTransform(1, 1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(400 - 96, 190 - 96, 0, 0),
            IsHitTestVisible = false
        };
        _splash = new Grid();
        _splash.Children.Add(_frameView);
        _splash.Children.Add(_readyRing);
        _splash.Children.Add(_ripple);
        _splash.Children.Add(_statusCover);
        _splash.Children.Add(_statusText);
        _splash.Children.Add(_versionCover);
        _splash.Children.Add(_versionText);
        Children.Add(_splash);
        Show(0);
        if (_progress is not null)
            _progress.Changed += (_, _) => Dispatcher.UIThread.Post(RefreshStatus);
    }

    public int FrameIndex => _index;

    public string StatusText => _status;

    public void Show(int index)
    {
        var bitmap = LoadingFrames.Load(index);
        var previous = _frameView.Source as Bitmap;
        _frameView.Source = bitmap;
        _index = index;
        previous?.Dispose();
    }

    public void AttachShell(Control shell)
    {
        _shell = shell;
        shell.HorizontalAlignment = HorizontalAlignment.Stretch;
        shell.VerticalAlignment = VerticalAlignment.Stretch;
        shell.Opacity = 1;
        Children.Insert(0, shell);
    }

    public void Play(Action onFinished)
    {
        _onFinished = onFinished;
        _clock.Restart();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LoadingFrames.FrameMilliseconds) };
        _timer.Tick += (_, _) => Advance();
        _timer.Start();
        RefreshStatus();
    }

    /// <summary>Force a named startup state for headless key-frame captures.</summary>
    public void ShowPreview(string status, string versionLine, bool ready)
    {
        _status = status;
        ApplyStatusVisual();
        if (ready)
        {
            _statusCover.IsVisible = true;
            _statusText.IsVisible = true;
            _statusText.Text = "✓ Ready";
            _statusText.Foreground = ReadyBrush;
            _statusText.FontWeight = FontWeight.SemiBold;
            var previous = _frameView.Source as Bitmap;
            _frameView.Source = LoadingFrames.LoadReady();
            previous?.Dispose();
            ApplyReadyVisual(1);
        }
        _versionText.Text = versionLine;
        _versionCover.IsVisible = versionLine != "Hydrotronics";
        _versionText.IsVisible = versionLine != "Hydrotronics";
    }

    private void Advance()
    {
        if (_finished)
            return;

        var elapsed = _clock.ElapsedMilliseconds;
        if (!_readyStarted)
        {
            var index = (int)(elapsed / LoadingFrames.FrameMilliseconds) % LoadingFrames.Count;
            if (index != _index)
                Show(index);
            RefreshStatus();
            if (CanEnterReady(elapsed))
                BeginReady();
            return;
        }
    }

    private bool CanEnterReady(long elapsedMs)
    {
        if (_progress is null)
            return false;
        if (_progress.LiveState != LiveConnectionState.Connected || !_progress.HasFirstData)
            return false;
        if (elapsedMs < MinimumVisible.TotalMilliseconds)
            return false;
        if (_loadingSensorsAt is null || DateTime.UtcNow - _loadingSensorsAt < LoadingSensorsHold)
            return false;
        return true;
    }

    private void RefreshStatus()
    {
        if (_readyStarted || _progress is null)
            return;

        var next = ChooseStatus();
        if (next == "Loading sensors" && _loadingSensorsAt is null)
            _loadingSensorsAt = DateTime.UtcNow;
        if (next != _status)
        {
            _status = next;
            ApplyStatusVisual();
        }

        var version = FormatVersion(_progress.ServerVersionText);
        if (_versionText.Text != version)
        {
            _versionText.Text = version;
            var custom = version != "Hydrotronics";
            _versionCover.IsVisible = custom;
            _versionText.IsVisible = custom;
        }
    }

    private string ChooseStatus()
    {
        if (_progress is null)
            return "Starting system";

        var state = _progress.LiveState;
        if (state is LiveConnectionState.Connecting or LiveConnectionState.Reconnecting)
            return "Connecting to garden controller";
        if (state == LiveConnectionState.Connected && !_progress.HasFirstData)
            return "Loading sensors";
        if (state == LiveConnectionState.Connected)
            return "Loading sensors";
        if (_clock.Elapsed >= UnreachableAfter)
            return "Can't reach the garden controller · retrying";
        if (state == LiveConnectionState.Disconnected && _clock.ElapsedMilliseconds > 0)
            return "Connecting to garden controller";
        return "Starting system";
    }

    private void ApplyStatusVisual()
    {
        var starting = _status == "Starting system";
        _statusCover.IsVisible = !starting;
        _statusText.IsVisible = !starting;
        _statusText.Text = _status;
        _statusText.Foreground = StatusBrush;
        _statusText.Opacity = 1;
    }

    private void BeginReady()
    {
        _readyStarted = true;
        var previous = _frameView.Source as Bitmap;
        _frameView.Source = LoadingFrames.LoadReady();
        previous?.Dispose();
        _status = "Ready";
        _statusCover.IsVisible = true;
        _statusText.IsVisible = true;
        _statusText.Text = "✓ Ready";
        _statusText.Foreground = ReadyBrush;
        _statusText.FontWeight = FontWeight.SemiBold;
        ApplyReadyVisual(0);
        AnimateReady();
    }

    private void ApplyReadyVisual(double amount)
    {
        _readyRing.Opacity = amount;
    }

    private void AnimateReady()
    {
        _readyRing.Opacity = 0;
        _readyRing.Transitions =
        [
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(600) }
        ];
        _readyRing.Opacity = 1;

        _ripple.Opacity = 0.7;
        if (_ripple.RenderTransform is ScaleTransform scale)
        {
            scale.Transitions =
            [
                new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromMilliseconds(900) },
                new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = TimeSpan.FromMilliseconds(900) }
            ];
            scale.ScaleX = 1.45;
            scale.ScaleY = 1.45;
        }

        _ripple.Transitions =
        [
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(900) }
        ];
        _ripple.Opacity = 0;

        var hold = new DispatcherTimer { Interval = ReadySettle + ReadyHold };
        hold.Tick += (_, _) =>
        {
            hold.Stop();
            BeginFade();
        };
        hold.Start();
    }

    private void BeginFade()
    {
        _splash.Transitions =
        [
            new DoubleTransition { Property = OpacityProperty, Duration = FadeDuration }
        ];
        _splash.Opacity = 0;
        var done = new DispatcherTimer { Interval = FadeDuration };
        done.Tick += (_, _) =>
        {
            done.Stop();
            Finish();
        };
        done.Start();
    }

    private void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        _timer?.Stop();
        _readyRing.Transitions = null;
        _ripple.Transitions = null;
        _splash.Transitions = null;
        _onFinished?.Invoke();
    }

    public void Handoff()
    {
        _timer?.Stop();
        if (_shell is null)
            return;
        _splash.IsVisible = false;
        Children.Remove(_splash);
    }

    private static Border Band(double top, double height) => new()
    {
        Height = height,
        Background = VoidBrush,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, top, 0, 0),
        IsVisible = false,
        IsHitTestVisible = false
    };

    private static TextBlock Label(double top, double size, IBrush brush, FontWeight weight) => new()
    {
        FontSize = size,
        FontWeight = weight,
        Foreground = brush,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, top, 0, 0),
        IsVisible = false
    };

    private static string FormatVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version) || version == "—")
            return "Hydrotronics";
        var text = version.Trim();
        if (!text.StartsWith('v') && !text.StartsWith('V'))
            text = "v" + text;
        return "Hydrotronics · " + text;
    }

    private sealed class StopwatchClock
    {
        private long _start;
        public void Restart() => _start = Environment.TickCount64;
        public long ElapsedMilliseconds => Environment.TickCount64 - _start;
        public TimeSpan Elapsed => TimeSpan.FromMilliseconds(ElapsedMilliseconds);
    }
}
