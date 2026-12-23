namespace Hydroponics.ApiClient.Camera;

/// <summary>User-facing camera copy. Never includes exception text, HTTP bodies, or host names.</summary>
public static class CameraStreamCopy
{
    public const string Connecting = "Connecting to camera…";
    public const string CameraOffline = "Camera offline";
    public const string ServerUnavailable = "Server unavailable";
    public const string Unsupported = "Can't show this stream";
}
