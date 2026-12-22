namespace Hydroponics.ApiClient.Camera;

/// <summary>
/// Emits a tiny JPEG on a timer so the mock kiosk can open the Video tab without a camera.
/// </summary>
public sealed class MockCameraStreamClient : ICameraStreamClient
{
    public static readonly byte[] TinyJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAgAAAQABAAD//gAQTGF2YzYwLjMxLjEwMgD/2wBDAAgEBAQEBAUFBQUFBQYGBgYGBgYGBgYGBgYHBwcICAgHBwcGBgcHCAgICAkJCQgICAgJCQoKCgwMCwsODg4RERT/xABNAAEBAAAAAAAAAAAAAAAAAAAABgEBAQEAAAAAAAAAAAAAAAAAAAQFEAEAAAAAAAAAAAAAAAAAAAAAEQEAAAAAAAAAAAAAAAAAAAAA/8AAEQgAJABAAwEiAAIRAAMRAP/aAAwDAQACEQMRAD8AhgEjJAAAAAAAAAAAAAAAAAAAAAAf/9k=");

    public async Task RunAsync(
        IReadOnlyList<CameraStreamEndpoint> endpoints,
        Func<byte[], CancellationToken, Task> onFrame,
        Action<CameraStreamPhase, string?> onPhase,
        CancellationToken cancellationToken)
    {
        if (endpoints.Count == 0)
        {
            onPhase(CameraStreamPhase.Unavailable, "Camera is not enabled");
            return;
        }

        onPhase(CameraStreamPhase.Connecting, null);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                onPhase(CameraStreamPhase.Live, null);
                await onFrame(TinyJpeg, cancellationToken).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        onPhase(CameraStreamPhase.Idle, null);
    }
}
