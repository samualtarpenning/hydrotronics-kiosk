using System.Net.Http.Headers;
using Hydroponics.ApiClient;
using Microsoft.Extensions.Options;

namespace Hydroponics.ApiClient.Camera;

/// <summary>
/// Pure C# MJPEG client. Uses its own <see cref="HttpClient"/> so the API resilience timeouts
/// cannot cancel a live stream. Reconnects with backoff and falls back from local to proxy.
/// </summary>
public sealed class HttpCameraStreamClient : ICameraStreamClient, IDisposable
{
    public static readonly TimeSpan ReadIdleTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly string _apiKey;

    public HttpCameraStreamClient(IOptions<HydroponicsClientOptions> options)
    {
        _apiKey = options.Value.ApiKey ?? "";
        _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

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

        var attempt = 0;
        var index = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var endpoint = endpoints[index];
            onPhase(CameraStreamPhase.Connecting, null);
            try
            {
                await ReadEndpointAsync(endpoint, onFrame, onPhase, cancellationToken).ConfigureAwait(false);
                attempt = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                onPhase(CameraStreamPhase.Idle, null);
                return;
            }
            catch (CameraStreamUnsupportedException exception)
            {
                onPhase(CameraStreamPhase.Unsupported, exception.MediaType);
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }

                onPhase(CameraStreamPhase.Idle, null);
                return;
            }
            catch (Exception)
            {
                onPhase(CameraStreamPhase.Offline, null);
                if (index + 1 < endpoints.Count)
                {
                    index++;
                    attempt = 0;
                    continue;
                }

                index = 0;
                try
                {
                    await Task.Delay(Backoff(attempt), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    onPhase(CameraStreamPhase.Idle, null);
                    return;
                }

                attempt++;
            }
        }

        onPhase(CameraStreamPhase.Idle, null);
    }

    public void Dispose() => _http.Dispose();

    private async Task ReadEndpointAsync(
        CameraStreamEndpoint endpoint,
        Func<byte[], CancellationToken, Task> onFrame,
        Action<CameraStreamPhase, string?> onPhase,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.Url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("multipart/x-mixed-replace"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/jpeg"));
        if (endpoint.SendApiKey && !string.IsNullOrEmpty(_apiKey))
            request.Headers.TryAddWithoutValidation("X-Api-Key", _apiKey);
        request.Headers.TryAddWithoutValidation("X-Api-Contract", ApiRoutes.ContractVersion);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Camera stream request failed.");

        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
        if (mediaType.Length > 0
            && !mediaType.Contains("multipart", StringComparison.OrdinalIgnoreCase)
            && !mediaType.Contains("jpeg", StringComparison.OrdinalIgnoreCase)
            && !mediaType.Contains("mjpeg", StringComparison.OrdinalIgnoreCase)
            && mediaType is not "application/octet-stream")
        {
            throw new CameraStreamUnsupportedException(mediaType);
        }

        var parser = new MjpegFrameParser();
        parser.SetBoundary(MjpegFrameParser.BoundaryFromContentType(response.Content.Headers.ContentType?.ToString()));

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var chunk = new byte[16 * 1024];
        var sawFrame = false;
        while (!cancellationToken.IsCancellationRequested)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            idle.CancelAfter(ReadIdleTimeout);
            int read;
            try
            {
                read = await stream.ReadAsync(chunk, idle.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IOException("Camera stream stalled.");
            }

            if (read == 0)
                throw new IOException("Camera stream ended.");

            parser.Append(chunk.AsSpan(0, read));
            while (parser.TryReadFrame(out var jpeg))
            {
                sawFrame = true;
                onPhase(CameraStreamPhase.Live, null);
                await onFrame(jpeg, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!sawFrame)
            throw new IOException("Camera stream produced no frames.");
    }

    public static TimeSpan Backoff(int attempt) => attempt switch
    {
        <= 0 => TimeSpan.FromMilliseconds(250),
        1 => TimeSpan.FromSeconds(1),
        2 => TimeSpan.FromSeconds(2),
        3 => TimeSpan.FromSeconds(5),
        _ => TimeSpan.FromSeconds(10)
    };
}

public sealed class CameraStreamUnsupportedException : Exception
{
    public CameraStreamUnsupportedException(string mediaType)
        : base(CameraStreamCopy.Unsupported)
    {
        MediaType = mediaType;
    }

    public string MediaType { get; }
}
