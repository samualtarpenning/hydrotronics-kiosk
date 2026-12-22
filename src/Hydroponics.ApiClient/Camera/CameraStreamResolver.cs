using Hydroponics.Core.Contract;

namespace Hydroponics.ApiClient.Camera;

public readonly record struct CameraStreamEndpoint(Uri Url, bool SendApiKey, bool IsLocal);

/// <summary>
/// Kiosk stream order: <c>localStreamUrl</c> first, then the authenticated proxy.
/// </summary>
public static class CameraStreamResolver
{
    public const string DefaultProxyPath = "/api/camera/stream";

    public static IReadOnlyList<CameraStreamEndpoint> Resolve(CameraConfigDto config, Uri apiBase)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(apiBase);
        if (!config.Enabled)
            return [];

        var endpoints = new List<CameraStreamEndpoint>();
        if (TryHttp(config.LocalStreamUrl, out var local))
            endpoints.Add(new CameraStreamEndpoint(local, SendApiKey: false, IsLocal: true));

        var proxy = string.IsNullOrWhiteSpace(config.ProxyStreamUrl) ? DefaultProxyPath : config.ProxyStreamUrl.Trim();
        if (TryHttp(proxy, out var absoluteProxy))
        {
            if (endpoints.All(item => item.Url != absoluteProxy))
                endpoints.Add(new CameraStreamEndpoint(absoluteProxy, SendApiKey: true, IsLocal: false));
        }
        else
        {
            var relative = proxy.TrimStart('/');
            var combined = new Uri(apiBase, relative);
            if (endpoints.All(item => item.Url != combined))
                endpoints.Add(new CameraStreamEndpoint(combined, SendApiKey: true, IsLocal: false));
        }

        return endpoints;
    }

    private static bool TryHttp(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed))
            return false;
        if (parsed.Scheme is not ("http" or "https"))
            return false;
        uri = parsed;
        return true;
    }
}
