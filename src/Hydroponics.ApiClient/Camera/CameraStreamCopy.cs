namespace Hydroponics.ApiClient.Camera;

/// <summary>User-facing camera copy. Never includes exception text, HTTP bodies, or host names.</summary>
public static class CameraStreamCopy
{
    public const string Connecting = "Connecting to Tent Cam…";
    public const string CameraOffline = "Camera offline";
    public const string ServerUnavailable = "Server unavailable";
    public const string CheckCamera = "Check the camera power and network";
    public const string CheckServer = "Check the network connection";
    public const string Unsupported = "Can't show this stream";
    public const string LocalLabel = "Tent Cam · Local";
}
