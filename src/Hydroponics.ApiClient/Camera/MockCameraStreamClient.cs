namespace Hydroponics.ApiClient.Camera;

/// <summary>
/// Emits a 1280×720 JPEG on a timer so the mock kiosk can open the Video tab without a camera.
/// </summary>
public sealed class MockCameraStreamClient : ICameraStreamClient
{
    public static readonly byte[] TinyJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAgAAAQABAAD//gAQTGF2YzYwLjMxLjEwMgD/2wBDAAgEBAQEBAUFBQUFBQYGBgYGBgYGBgYGBgYHBwcICAgHBwcGBgcHCAgICAkJCQgICAgJCQoKCgwMCwsODg4RERT/xABNAAEBAAAAAAAAAAAAAAAAAAAABgEBAQEAAAAAAAAAAAAAAAAAAAQFEAEAAAAAAAAAAAAAAAAAAAAAEQEAAAAAAAAAAAAAAAAAAAAA/8AAEQgAJABAAwEiAAIRAAMRAP/aAAwDAQACEQMRAD8AhgEjJAAAAAAAAAAAAAAAAAAAAAAf/9k=");

    public static readonly byte[] TentJpeg = LoadTentJpeg();

    /// <summary>When true, the mock reports the camera as unreachable and emits no frames.</summary>
    public bool Offline { get; set; }

    /// <summary>When true, the mock opens the stream and then stops sending frames.</summary>
    public bool StallAfterFirstFrame { get; set; }

    public TimeSpan FrameInterval { get; set; } = TimeSpan.FromMilliseconds(200);

    public async Task RunAsync(
        IReadOnlyList<CameraStreamEndpoint> endpoints,
        Func<byte[], CancellationToken, Task> onFrame,
        Action<CameraStreamPhase, string?> onPhase,
        CancellationToken cancellationToken)
    {
        if (endpoints.Count == 0)
        {
            onPhase(CameraStreamPhase.Unavailable, null);
            return;
        }

        onPhase(CameraStreamPhase.Connecting, null);
        try
        {
            var frames = 0;
            var stalled = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (Offline)
                {
                    onPhase(CameraStreamPhase.Offline, null);
                    frames = 0;
                    stalled = false;
                    await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (stalled)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                onPhase(CameraStreamPhase.Live, null);
                await onFrame(TentJpeg, cancellationToken).ConfigureAwait(false);
                frames++;
                if (StallAfterFirstFrame && frames >= 1)
                {
                    stalled = true;
                    continue;
                }

                await Task.Delay(FrameInterval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        onPhase(CameraStreamPhase.Idle, null);
    }

    private static byte[] LoadTentJpeg()
    {
        var assembly = typeof(MockCameraStreamClient).Assembly;
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(item => item.EndsWith("tent-cam-1280x720.jpg", StringComparison.OrdinalIgnoreCase));
        if (name is null)
            return TinyJpeg;
        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
            return TinyJpeg;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
