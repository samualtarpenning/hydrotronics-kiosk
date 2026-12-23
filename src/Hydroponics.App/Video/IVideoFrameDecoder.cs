using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hydroponics.App.Video;

public interface IVideoFrameDecoder
{
    /// <summary>Decode a JPEG off the UI thread. The returned image may be reused on the next frame.</summary>
    IImage? Decode(byte[] jpeg);

    void Release(IImage? frame);
}

/// <summary>
/// Decodes MJPEG into a pair of reused <see cref="WriteableBitmap"/> slots so the Pi does not
/// allocate a new bitmap on every frame.
/// </summary>
public sealed class AvaloniaJpegDecoder : IVideoFrameDecoder, IDisposable
{
    private readonly WriteableBitmap?[] _slots = new WriteableBitmap?[2];
    private int _slot;
    private bool _disposed;

    public IImage? Decode(byte[] jpeg)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var stream = new MemoryStream(jpeg, writable: false);
        using var decoded = new Bitmap(stream);
        var size = decoded.PixelSize;
        var format = decoded.Format ?? PixelFormat.Bgra8888;
        var alpha = decoded.AlphaFormat ?? AlphaFormat.Premul;
        var index = _slot;
        _slot ^= 1;
        var target = _slots[index];
        if (target is null || target.PixelSize != size || target.Format != format)
        {
            target?.Dispose();
            target = new WriteableBitmap(size, decoded.Dpi, format, alpha);
            _slots[index] = target;
        }

        using (var framebuffer = target.Lock())
            decoded.CopyPixels(framebuffer, alpha);

        return target;
    }

    public void Release(IImage? frame)
    {
        // Frames are owned and reused by this decoder.
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i]?.Dispose();
            _slots[i] = null;
        }
    }
}

public sealed class NullVideoFrameDecoder : IVideoFrameDecoder
{
    public IImage? Decode(byte[] jpeg) => StubFrame.Instance;

    public void Release(IImage? frame)
    {
    }

    private sealed class StubFrame : IImage
    {
        public static readonly StubFrame Instance = new();

        public Size Size { get; } = new(1280, 720);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
