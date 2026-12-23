using Hydroponics.Core.Contract;

namespace Hydroponics.ApiClient.Camera;

public readonly record struct CameraStreamEndpoint(Uri Url, bool SendApiKey, bool IsLocal);

/// <summary>
/// Kiosk stream order: <c>localStreamUrl</c> first, then the authenticated proxy on the local API.
/// Off-network and tunnel hosts are skipped so the panel stays on the local server.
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
        if (TryLocalHttp(config.LocalStreamUrl, out var local))
            endpoints.Add(new CameraStreamEndpoint(local, SendApiKey: false, IsLocal: true));

        var proxy = string.IsNullOrWhiteSpace(config.ProxyStreamUrl) ? DefaultProxyPath : config.ProxyStreamUrl.Trim();
        Uri combined;
        if (TryHttp(proxy, out var absoluteProxy) && IsAllowedHost(absoluteProxy, apiBase))
            combined = absoluteProxy;
        else
        {
            var relative = DefaultProxyPath.TrimStart('/');
            if (!TryHttp(proxy, out _) && !string.IsNullOrWhiteSpace(proxy) && !IsBlockedHostName(proxy))
                relative = proxy.TrimStart('/');
            combined = new Uri(apiBase, relative);
        }

        if (endpoints.All(item => item.Url != combined))
            endpoints.Add(new CameraStreamEndpoint(combined, SendApiKey: true, IsLocal: false));

        return endpoints;
    }

    public static bool IsBlockedHostName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        return value.Contains("cloudflare", StringComparison.OrdinalIgnoreCase)
            || value.Contains("trycloudflare", StringComparison.OrdinalIgnoreCase)
            || value.Contains("cfargotunnel", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryLocalHttp(string? value, out Uri uri)
    {
        uri = null!;
        if (!TryHttp(value, out var parsed))
            return false;
        if (!IsLanOrLoopback(parsed))
            return false;
        uri = parsed;
        return true;
    }

    private static bool TryHttp(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value) || IsBlockedHostName(value))
            return false;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed))
            return false;
        if (parsed.Scheme is not ("http" or "https"))
            return false;
        uri = parsed;
        return true;
    }

    private static bool IsAllowedHost(Uri uri, Uri apiBase) =>
        IsLanOrLoopback(uri) || string.Equals(uri.Host, apiBase.Host, StringComparison.OrdinalIgnoreCase);

    private static bool IsLanOrLoopback(Uri uri)
    {
        if (uri.IsLoopback)
            return true;
        if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!System.Net.IPAddress.TryParse(uri.Host, out var address))
            return uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || bytes[0] == 127
            || (bytes[0] == 192 && bytes[1] == 168)
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31);
    }
}
