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
/// Telemetry is applied from SignalR readings and actuator events.
/// </summary>
public partial class VideoViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan StallAfter = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan SnapshotConfirmFor = TimeSpan.FromSeconds(3);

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
    private int _decodeBusy;
    private bool _visible;
    private bool _disposed;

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
        StatusMessage = "Connecting to Tent Cam…";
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
    [ObservableProperty] private string _cameraLabel = "Tent Cam · Local";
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
            _run = RunAsync(_session.Token);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? session;
        lock (_gate)
        {
            session = _session;
            _session = null;
            _run = null;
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
            ClearFrame();
            ApplyPhase(CameraStreamPhase.Idle, null);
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
                ViewportState = VideoViewportState.Stalled;
                LivePillText = "STALLED";
                LiveDotIsRed = false;
                ShowLivePill = true;
                UpdatedIsStale = true;
                UpdatedText = "Last frame " + Math.Max(1, (int)age.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s ago";
                CanCapture = false;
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

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        _ui.Post(() => ApplyPhase(CameraStreamPhase.Connecting, null));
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
                ApplyPhase(CameraStreamPhase.Offline, "Server unavailable");
                StatusDetail = "Check the camera power and network";
            });
            return;
        }

        LastConfig = config;
        var endpoints = CameraStreamResolver.Resolve(config, _apiBase);
        LastEndpoints = endpoints;
        if (!config.Enabled || endpoints.Count == 0)
        {
            _ui.Post(() => ApplyPhase(CameraStreamPhase.Unavailable, "Camera offline"));
            return;
        }

        _ui.Post(() => CameraLabel = endpoints[0].IsLocal ? "Tent Cam · Local" : "Tent Cam · Local");

        try
        {
            await _stream.RunAsync(
                endpoints,
                OnFrameAsync,
                (phase, detail) => _ui.Post(() => ApplyPhase(phase, detail)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private Task OnFrameAsync(byte[] jpeg, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.CompletedTask;
        if (Interlocked.CompareExchange(ref _decodeBusy, 1, 0) != 0)
            return Task.CompletedTask;

        try
        {
            IImage? decoded;
            try
            {
                decoded = _decoder.Decode(jpeg);
            }
            catch (Exception)
            {
                _ui.Post(() => ApplyPhase(CameraStreamPhase.Unsupported, "Can't show this stream"));
                return Task.CompletedTask;
            }

            _ui.Post(() => SwapFrame(decoded));
        }
        finally
        {
            Interlocked.Exchange(ref _decodeBusy, 0);
        }

        return Task.CompletedTask;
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
        _lastFrameAt = _clock.UtcNow;
        UpdatedIsStale = false;
        UpdatedText = "Updated " + _clock.DisplayNow.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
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
        _decoder.Release(previous);
    }

    private void ApplyPhase(CameraStreamPhase phase, string? detail)
    {
        ViewportState = phase switch
        {
            CameraStreamPhase.Connecting => VideoViewportState.Connecting,
            CameraStreamPhase.Live => VideoViewportState.Live,
            CameraStreamPhase.Offline => VideoViewportState.Offline,
            CameraStreamPhase.Unavailable => VideoViewportState.Unavailable,
            CameraStreamPhase.Unsupported => VideoViewportState.Unsupported,
            _ => VideoViewportState.Idle
        };
        ShowConnecting = ViewportState == VideoViewportState.Connecting;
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
        StatusMessage = ViewportState switch
        {
            VideoViewportState.Connecting => "Connecting to Tent Cam…",
            VideoViewportState.Offline => detail == "Server unavailable" ? "Server unavailable" : "Camera offline",
            VideoViewportState.Unavailable => "Camera offline",
            VideoViewportState.Unsupported => "Can't show this stream",
            _ => StatusMessage
        };
        StatusDetail = ViewportState switch
        {
            VideoViewportState.Offline or VideoViewportState.Unavailable => "Check the camera power and network",
            VideoViewportState.Unsupported => detail ?? "",
            _ => ""
        };
        if (!string.IsNullOrWhiteSpace(detail) && ViewportState == VideoViewportState.Offline && detail == "Server unavailable")
            StatusMessage = "Server unavailable";
    }

    private static void CopyMetric(MetricViewModel from, MetricViewModel to)
    {
        to.ValueText = from.DisplayValueText;
        to.UnitText = from.UnitText;
        to.StatusText = from.StatusText;
        to.IsOk = from.IsOk;
        to.IsWarning = from.IsWarning;
        to.IsCritical = from.IsCritical;
        to.IsOffline = from.IsOffline;
        to.IsInstalled = from.IsInstalled;
    }

    private static string FormatClock(DateTimeOffset local) =>
        local.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
