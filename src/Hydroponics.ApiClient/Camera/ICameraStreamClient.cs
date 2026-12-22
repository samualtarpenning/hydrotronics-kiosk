namespace Hydroponics.ApiClient.Camera;

public enum CameraStreamPhase
{
    Idle,
    Connecting,
    Live,
    Offline,
    Unavailable,
    Unsupported
}

/// <summary>
/// Pulls MJPEG frames until cancelled. Implementations must stop sockets immediately when
/// <paramref name="cancellationToken"/> fires so the Pi uses no stream CPU off the Video tab.
/// </summary>
public interface ICameraStreamClient
{
    Task RunAsync(
        IReadOnlyList<CameraStreamEndpoint> endpoints,
        Func<byte[], CancellationToken, Task> onFrame,
        Action<CameraStreamPhase, string?> onPhase,
        CancellationToken cancellationToken);
}
