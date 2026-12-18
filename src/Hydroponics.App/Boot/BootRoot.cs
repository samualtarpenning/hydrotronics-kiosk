using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Hydroponics.App.Boot;

/// <summary>
/// Full-screen ready sequence shown as the first DRM frame.
/// Avalonia's KMS modeset replaces the previous framebuffer with a cleared buffer,
/// so whatever this control paints is the first thing the panel shows after that handoff.
/// The sequence plays once and holds the last frame. <see cref="Handoff"/> then puts the
/// shell underneath that frame and drops the splash on the following render, so the flip
/// goes from Ready to the UI without a cleared frame in between.
/// </summary>
public sealed class BootRoot : Grid
{
    private readonly Image _frameView;
    private DispatcherTimer? _timer;
    private readonly StopwatchClock _clock = new();
    private int _index = -1;
    private bool _finished;
    private Action? _onFinished;

    public BootRoot()
    {
        Cursor = new Cursor(StandardCursorType.None);
        Background = Brushes.Black;
        _frameView = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Stretch
        };
        RenderOptions.SetBitmapInterpolationMode(_frameView, BitmapInterpolationMode.None);
        Children.Add(_frameView);
        Show(0);
    }

    public int FrameIndex => _index;

    public void Show(int index)
    {
        var bitmap = ReadyFrames.Load(index);
        var previous = _frameView.Source as Bitmap;
        _frameView.Source = bitmap;
        _index = index;
        previous?.Dispose();
    }

    /// <summary>Advance on the designer's 40 ms clock. The callback runs on the last frame, before the splash is removed.</summary>
    public void Play(Action onFinished)
    {
        _onFinished = onFinished;
        _clock.Restart();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ReadyFrames.FrameMilliseconds) };
        _timer.Tick += (_, _) => Advance();
        _timer.Start();
    }

    public void Handoff(Control shell)
    {
        _timer?.Stop();
        shell.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Stretch;
        shell.VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Stretch;
        if (_frameView.Source is Bitmap still)
            Background = new ImageBrush(still) { Stretch = Stretch.Fill };
        Children.Insert(0, shell);
        _frameView.IsVisible = false;
        Dispatcher.UIThread.Post(ReleaseFrame, DispatcherPriority.Loaded);
    }

    private void Advance()
    {
        if (_finished)
            return;

        var elapsed = _clock.ElapsedMilliseconds;
        var index = (int)(elapsed / ReadyFrames.FrameMilliseconds);
        if (index > ReadyFrames.Count - 1)
            index = ReadyFrames.Count - 1;
        if (index != _index)
            Show(index);

        // Hold the last frame for its own 40 ms, the same as every earlier frame, then hand off.
        if (index == ReadyFrames.Count - 1 && elapsed >= ReadyFrames.Count * ReadyFrames.FrameMilliseconds)
        {
            _finished = true;
            _timer?.Stop();
            _onFinished?.Invoke();
        }
    }

    private void ReleaseFrame()
    {
        Background = Brushes.Transparent;
        if (_frameView.Source is Bitmap bitmap)
        {
            _frameView.Source = null;
            bitmap.Dispose();
        }
    }

    /// <summary>Tiny stopwatch stand-in so tests can run without a timer abstraction package.</summary>
    private sealed class StopwatchClock
    {
        private long _start;

        public void Restart() => _start = Environment.TickCount64;

        public long ElapsedMilliseconds => Environment.TickCount64 - _start;
    }
}
