using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.ApiClient;
using Hydroponics.ApiClient.Camera;
using Hydroponics.App.Navigation;
using Hydroponics.App.Threading;
using Hydroponics.App.Video;
using Hydroponics.Core.Api;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Time;

namespace Hydroponics.App.ViewModels;

public enum VideoViewportState
{
    Idle,
    Connecting,
    Live,
    Stalled,
    Offline,
    Unavailable,
    Unsupported
}

/// <summary>
/// Kiosk live camera. The MJPEG stream runs only while this tab is visible.
/// Telemetry is applied from live readings and actuator events.
/// </summary>
public partial class VideoViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan DefaultStallAfter = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan SnapshotConfirmFor = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan MinFrameInterval = TimeSpan.FromMilliseconds(33);

    public TimeSpan StallAfter { get; set; } = DefaultStallAfter;

    private readonly IHydroponicsApi _api;
    private readonly ICameraStreamClient _stream;
    private readonly IUiThread _ui;
    private readonly IVideoFrameDecoder _decoder;
    private readonly IServerClock _clock;
    private readonly Uri _apiBase;
    private readonly object _gate = new();
    private CancellationTokenSource? _session;
    private Task? _run;
    private IImage? _frame;
    private DateTimeOffset _lastFrameAt;
    private DateTimeOffset _lastFrameDisplay;
    private long _lastAcceptedTick;
    private int _decodeBusy;
    private int _reconnectAttempt;
    private bool _visible;
    private bool _disposed;
    private bool _holdingLastFrame;
    private bool _stallRestarted;
    private int _epoch;

    public VideoViewModel(
        TopBarViewModel chrome,
        IHydroponicsApi api,
        ICameraStreamClient stream,
        IUiThread ui,
        IVideoFrameDecoder decoder,
        IServerClock clock,
        HydroponicsClientOptions? options = null)
    {
        Chrome = chrome;
        _api = api;
        _stream = stream;
        _ui = ui;
        _decoder = decoder;
        _clock = clock;
        var baseUrl = options?.BaseUrl ?? "http://192.168.1.112:8080";
        _apiBase = HydroponicsClientServiceCollectionExtensions.NormalizeBaseAddress(baseUrl);
        Temperature = new MetricViewModel { UnitText = "°F" };
        Humidity = new MetricViewModel { UnitText = "%" };
        Vpd = new MetricViewModel { UnitText = "kPa" };
        Ph = new MetricViewModel { UnitText = "pH" };
        Lights = new DeviceViewModel();
        TentNowTime = FormatClock(_clock.DisplayNow);
        UpdatedText = "";
        CaptureLabel = "Capture still";
        ViewportState = VideoViewportState.Idle;
        StatusMessage = CameraStreamCopy.Connecting;
        CameraDiagnostic = "Camera idle";
    }

    public TopBarViewModel Chrome { get; }

    public INavigationService? Navigation { get; set; }

    public MetricViewModel Temperature { get; }
    public MetricViewModel Humidity { get; }
    public MetricViewModel Vpd { get; }
    public MetricViewModel Ph { get; }
    public DeviceViewModel Lights { get; }

    [ObservableProperty] private IImage? _frameImage;
    [ObservableProperty] private VideoViewportState _viewportState;
    [ObservableProperty] private string _statusMessage;
    [ObservableProperty] private string _statusDetail = "";
    [ObservableProperty] private string _updatedText;
    [ObservableProperty] private string _tentNowTime;
    [ObservableProperty] private string _cameraLabel = CameraStreamCopy.LocalLabel;
    [ObservableProperty] private string _captureLabel;
    [ObservableProperty] private bool _isFullScreen;
    [ObservableProperty] private bool _canCapture;
    [ObservableProperty] private bool _showRetry;
    [ObservableProperty] private bool _showLivePill;
    [ObservableProperty] private bool _liveDotIsRed;
    [ObservableProperty] private string _livePillText = "LIVE";
    [ObservableProperty] private bool _updatedIsStale;
    [ObservableProperty] private bool _showConnecting;
    [ObservableProperty] private bool _showOffline;
    [ObservableProperty] private bool _showUnsupported;
    [ObservableProperty] private bool _hasFrame;
    [ObservableProperty] private bool _showTimestamp;
    [ObservableProperty] private string _cameraDiagnostic;

    public bool ShowTabBar => !IsFullScreen;
    public bool ShowChrome => !IsFullScreen;
    public string LightsStateText => Lights.IsOn ? "On" : "Off";
    public string LightsModeText => Lights.IsManual ? "MANUAL" : "AUTO";

    public TimeSpan SnapshotConfirmDelay { get; set; } = SnapshotConfirmFor;

    public CameraConfigDto? LastConfig { get; private set; }

    public IReadOnlyList<CameraStreamEndpoint> LastEndpoints { get; private set; } = [];

    public bool IsStreaming
    {
        get
        {
            lock (_gate)
                return _run is { IsCompleted: false };
        }
    }

    partial void OnIsFullScreenChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowTabBar));
        OnPropertyChanged(nameof(ShowChrome));
    }

    public void SetVisible(bool visible)
    {
        if (_disposed)
            return;
        if (visible)
        {
            _visible = true;
            Start();
            return;
        }

        _visible = false;
        IsFullScreen = false;
        Stop();
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || !_visible)
                return;
            if (_run is { IsCompleted: false })
                return;
            _session?.Dispose();
            _session = new CancellationTokenSource();
            var epoch = ++_epoch;
            _run = RunAsync(_session.Token, epoch);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? session;
        int epoch;
        lock (_gate)
        {
            session = _session;
            _session = null;
            _run = null;
            epoch = ++_epoch;
        }

        try
        {
            session?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        session?.Dispose();
        _ui.Post(() =>
        {
            if (epoch != _epoch)
                return;
            ClearFrame();
            _holdingLastFrame = false;
            ApplyPhase(CameraStreamPhase.Idle, null);
            CameraDiagnostic = "Camera idle";
        });
    }

    public void Tick()
    {
        TentNowTime = FormatClock(_clock.DisplayNow);
        if (ViewportState is VideoViewportState.Live or VideoViewportState.Stalled && _lastFrameAt != default)
        {
            var age = _clock.UtcNow - _lastFrameAt;
            if (age >= StallAfter)
            {
                EnterStalled(age);
                if (IsStreaming && !_stallRestarted)
                {
                    _stallRestarted = true;
                    RestartKeepingFrame();
                }
            }
        }
    }

    public void ApplyTelemetryFromHome(HomeViewModel home)
    {
        CopyMetric(home.Temperature, Temperature);
        CopyMetric(home.Humidity, Humidity);
        CopyMetric(home.Vpd, Vpd);
        CopyMetric(home.Ph, Ph);
        Lights.IsOn = home.Lights.IsOn;
        Lights.IsManual = home.Lights.IsManual;
        Lights.StateText = home.Lights.IsOn ? "On" : "Off";
        Lights.ModeText = home.Lights.IsManual ? "MANUAL" : "AUTO";
        OnPropertyChanged(nameof(LightsStateText));
        OnPropertyChanged(nameof(LightsModeText));
        TentNowTime = FormatClock(_clock.DisplayNow);
    }

    public void ApplyActuator(ActuatorDto actuator)
    {
        if (Hydroponics.Core.Actuation.ActuatorKinds.Canonical(actuator.Kind) != Hydroponics.Core.Actuation.ActuatorKinds.Light)
            return;
        Lights.IsOn = actuator.On;
        Lights.IsManual = actuator.Mode == "manual";
        Lights.StateText = actuator.On ? "On" : "Off";
        Lights.ModeText = Lights.IsManual ? "MANUAL" : "AUTO";
        OnPropertyChanged(nameof(LightsStateText));
        OnPropertyChanged(nameof(LightsModeText));
    }

    [RelayCommand]
    private async Task CaptureStill()
    {
        if (!CanCapture)
            return;
        CaptureLabel = "Saving…";
        CanCapture = false;
        try
        {
            var still = await _api.CaptureCameraSnapshotAsync(CancellationToken.None).ConfigureAwait(false);
            var local = _clock.ToDisplay(still.CapturedAtUtc);
            var stamp = local.ToString("h:mm tt", CultureInfo.InvariantCulture);
            _ui.Post(() => CaptureLabel = "Still saved · " + stamp);
            await Task.Delay(SnapshotConfirmDelay).ConfigureAwait(false);
        }
        catch (Exception)
        {
            _ui.Post(() => CaptureLabel = "Could not save still");
            await Task.Delay(SnapshotConfirmDelay).ConfigureAwait(false);
        }
        finally
        {
            _ui.Post(() =>
            {
                CaptureLabel = "Capture still";
                CanCapture = ViewportState == VideoViewportState.Live;
            });
        }
    }

    [RelayCommand]
    private void ToggleFullScreen() => IsFullScreen = !IsFullScreen;

    [RelayCommand]
    private void ExitFullScreen()
    {
        if (IsFullScreen)
            IsFullScreen = false;
    }

    [RelayCommand]
    private void Retry()
    {
        _reconnectAttempt = 0;
        Stop();
        if (_visible)
            Start();
    }

    [RelayCommand] private void OpenTrends(string? metric) => Navigation?.Navigate(NavigationKeys.Trends, metric);

    [RelayCommand] private void OpenControls() => Navigation?.Navigate(NavigationKeys.Controls);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _visible = false;
        Stop();
        ClearFrame();
    }

    private async Task RunAsync(CancellationToken cancellationToken, int epoch)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            _ui.Post(() =>
            {
                if (epoch != _epoch)
                    return;
                if (_holdingLastFrame && HasFrame)
                    EnterStalled(_clock.UtcNow - _lastFrameAt);
                else
                    ApplyPhase(CameraStreamPhase.Connecting, null);
            });

            CameraConfigDto config;
            try
            {
                config = await _api.GetCameraConfigAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                _ui.Post(() =>
                {
                    if (epoch != _epoch)
                        return;
                    ApplyPhase(CameraStreamPhase.Offline, CameraStreamCopy.ServerUnavailable);
                });
                if (!await DelayBackoffAsync(cancellationToken).ConfigureAwait(false))
                    return;
                continue;
            }

            LastConfig = config;
            var endpoints = CameraStreamResolver.Resolve(config, _apiBase);
            LastEndpoints = endpoints;
            if (!config.Enabled || endpoints.Count == 0)
            {
                _ui.Post(() =>
                {
                    if (epoch != _epoch)
                        return;
                    ApplyPhase(CameraStreamPhase.Unavailable, null);
                });
                if (!await DelayBackoffAsync(cancellationToken).ConfigureAwait(false))
                    return;
                continue;
            }

            _ui.Post(() => CameraLabel = CameraStreamCopy.LocalLabel);

            try
            {
                await _stream.RunAsync(
                    endpoints,
                    OnFrameAsync,
                    (phase, detail) => _ui.Post(() =>
                    {
                        if (epoch != _epoch)
                            return;
                        ApplyPhase(phase, detail);
                    }),
                    cancellationToken).ConfigureAwait(false);
                _reconnectAttempt = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (cancellationToken.IsCancellationRequested)
                return;
            if (!await DelayBackoffAsync(cancellationToken).ConfigureAwait(false))
                return;
        }
    }

    private async Task<bool> DelayBackoffAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(HttpCameraStreamClient.Backoff(_reconnectAttempt), cancellationToken).ConfigureAwait(false);
            _reconnectAttempt++;
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private Task OnFrameAsync(byte[] jpeg, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || !_visible)
            return Task.CompletedTask;

        var tick = Environment.TickCount64;
        if (_lastAcceptedTick != 0 && tick - _lastAcceptedTick < MinFrameInterval.TotalMilliseconds)
            return Task.CompletedTask;
        if (Interlocked.CompareExchange(ref _decodeBusy, 1, 0) != 0)
            return Task.CompletedTask;

        _lastAcceptedTick = tick;
        var copy = jpeg;
        _ = Task.Run(() => DecodeAndPresent(copy), CancellationToken.None);
        return Task.CompletedTask;
    }

    private void DecodeAndPresent(byte[] jpeg)
    {
        IImage? decoded;
        try
        {
            decoded = _decoder.Decode(jpeg);
        }
        catch (Exception)
        {
            Interlocked.Exchange(ref _decodeBusy, 0);
            _ui.Post(() =>
            {
                if (!_visible)
                    return;
                ApplyPhase(CameraStreamPhase.Unsupported, "JPEG");
            });
            return;
        }

        _ui.Post(() =>
        {
            try
            {
                SwapFrame(decoded);
            }
            finally
            {
                Interlocked.Exchange(ref _decodeBusy, 0);
            }
        });
    }

    private void SwapFrame(IImage? next)
    {
        if (!_visible)
        {
            _decoder.Release(next);
            return;
        }

        var previous = _frame;
        _frame = next;
        FrameImage = next;
        HasFrame = next is not null;
        ShowTimestamp = HasFrame;
        _lastFrameAt = _clock.UtcNow;
        _lastFrameDisplay = _clock.DisplayNow;
        _holdingLastFrame = HasFrame;
        UpdatedIsStale = false;
        UpdatedText = "Updated " + _lastFrameDisplay.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
        _stallRestarted = false;
        ApplyPhase(CameraStreamPhase.Live, null);
        if (previous is not null && !ReferenceEquals(previous, next))
            _decoder.Release(previous);
    }

    private void ClearFrame()
    {
        var previous = _frame;
        _frame = null;
        FrameImage = null;
        HasFrame = false;
        ShowTimestamp = false;
        _decoder.Release(previous);
    }

    private void RestartKeepingFrame()
    {
        CancellationTokenSource? session;
        lock (_gate)
        {
            session = _session;
            _session = null;
            _run = null;
            _epoch++;
        }

        try
        {
            session?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        session?.Dispose();
        if (_visible)
            Start();
    }

    private void EnterStalled(TimeSpan age)
    {
        ViewportState = VideoViewportState.Stalled;
        LivePillText = "STALLED";
        LiveDotIsRed = false;
        ShowLivePill = true;
        ShowConnecting = false;
        ShowOffline = false;
        ShowUnsupported = false;
        ShowRetry = false;
        UpdatedIsStale = true;
        ShowTimestamp = HasFrame;
        var seconds = Math.Max(1, (int)age.TotalSeconds);
        UpdatedText = "Last frame " + seconds.ToString(CultureInfo.InvariantCulture) + " s ago";
        CanCapture = false;
        CameraDiagnostic = "Last frame at " + _lastFrameDisplay.ToString("h:mm tt", CultureInfo.InvariantCulture);
        _holdingLastFrame = HasFrame;
    }

    private void ApplyPhase(CameraStreamPhase phase, string? detail)
    {
        if (phase == CameraStreamPhase.Idle)
        {
            ViewportState = VideoViewportState.Idle;
            ShowConnecting = false;
            ShowOffline = false;
            ShowUnsupported = false;
            ShowRetry = false;
            ShowLivePill = false;
            CanCapture = false;
            return;
        }

        if (phase is CameraStreamPhase.Connecting && _holdingLastFrame && HasFrame)
        {
            EnterStalled(_lastFrameAt == default ? TimeSpan.FromSeconds(10) : _clock.UtcNow - _lastFrameAt);
            return;
        }

        if (phase is CameraStreamPhase.Offline or CameraStreamPhase.Unavailable)
        {
            ClearFrame();
            _holdingLastFrame = false;
        }

        ViewportState = phase switch
        {
            CameraStreamPhase.Connecting => VideoViewportState.Connecting,
            CameraStreamPhase.Live => VideoViewportState.Live,
            CameraStreamPhase.Offline => VideoViewportState.Offline,
            CameraStreamPhase.Unavailable => VideoViewportState.Unavailable,
            CameraStreamPhase.Unsupported => VideoViewportState.Unsupported,
            _ => VideoViewportState.Idle
        };
        ShowConnecting = ViewportState == VideoViewportState.Connecting && !HasFrame;
        ShowOffline = ViewportState is VideoViewportState.Offline or VideoViewportState.Unavailable;
        ShowUnsupported = ViewportState == VideoViewportState.Unsupported;
        ShowRetry = ShowOffline;
        ShowLivePill = ViewportState is VideoViewportState.Live or VideoViewportState.Stalled or VideoViewportState.Offline or VideoViewportState.Unavailable;
        LiveDotIsRed = ViewportState == VideoViewportState.Live;
        LivePillText = ViewportState switch
        {
            VideoViewportState.Live => "LIVE",
            VideoViewportState.Stalled => "STALLED",
            VideoViewportState.Offline or VideoViewportState.Unavailable => "OFFLINE",
            _ => "LIVE"
        };
        CanCapture = ViewportState == VideoViewportState.Live;
        var serverDown = detail == CameraStreamCopy.ServerUnavailable;
        StatusMessage = ViewportState switch
        {
            VideoViewportState.Connecting => CameraStreamCopy.Connecting,
            VideoViewportState.Offline => serverDown ? CameraStreamCopy.ServerUnavailable : CameraStreamCopy.CameraOffline,
            VideoViewportState.Unavailable => CameraStreamCopy.CameraOffline,
            VideoViewportState.Unsupported => CameraStreamCopy.Unsupported,
            _ => StatusMessage
        };
        StatusDetail = ViewportState switch
        {
            VideoViewportState.Offline when serverDown => CameraStreamCopy.CheckServer,
            VideoViewportState.Offline or VideoViewportState.Unavailable => CameraStreamCopy.CheckCamera,
            _ => ""
        };
        ShowTimestamp = HasFrame && ViewportState is VideoViewportState.Live or VideoViewportState.Stalled;
        CameraDiagnostic = ViewportState switch
        {
            VideoViewportState.Live => "Live · local stream",
            VideoViewportState.Connecting => "Connecting",
            VideoViewportState.Stalled => "Last frame at " + _lastFrameDisplay.ToString("h:mm tt", CultureInfo.InvariantCulture),
            VideoViewportState.Unsupported => string.IsNullOrWhiteSpace(detail) ? CameraStreamCopy.Unsupported : "Unsupported stream (" + detail + ")",
            VideoViewportState.Offline when serverDown => CameraStreamCopy.ServerUnavailable,
            VideoViewportState.Offline or VideoViewportState.Unavailable => CameraStreamCopy.CameraOffline,
            _ => CameraDiagnostic
        };
        if (ViewportState == VideoViewportState.Live)
            _reconnectAttempt = 0;
        if (ViewportState is VideoViewportState.Offline or VideoViewportState.Unavailable or VideoViewportState.Unsupported)
            _holdingLastFrame = false;
    }

    private static void CopyMetric(MetricViewModel from, MetricViewModel to)
    {
        to.IsInstalled = from.IsInstalled;
        to.IsOk = from.IsOk;
        to.IsWarning = from.IsWarning;
        to.IsCritical = from.IsCritical;
        to.IsOffline = from.IsOffline;
        to.StatusText = from.IsInstalled ? from.StatusText : "";
        if (!from.IsInstalled)
        {
            to.ValueText = "Not installed";
            to.UnitText = "";
            return;
        }

        to.ValueText = from.IsOffline || from.ValueText is "—" or "--" ? "—" : from.ValueText;
        to.UnitText = to.ValueText == "—" ? "" : from.UnitText;
    }

    private static string FormatClock(DateTimeOffset local) =>
        local.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
