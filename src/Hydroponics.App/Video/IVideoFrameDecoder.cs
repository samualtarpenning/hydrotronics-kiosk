using Avalonia.Media;

namespace Hydroponics.App.Video;

public interface IVideoFrameDecoder
{
    IImage? Decode(byte[] jpeg);

    void Release(IImage? frame);
}

public sealed class AvaloniaJpegDecoder : IVideoFrameDecoder
{
    public IImage? Decode(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg, writable: false);
        return new Avalonia.Media.Imaging.Bitmap(stream);
    }

    public void Release(IImage? frame)
    {
        if (frame is IDisposable disposable)
            disposable.Dispose();
    }
}

public sealed class NullVideoFrameDecoder : IVideoFrameDecoder
{
    public IImage? Decode(byte[] jpeg) => null;

    public void Release(IImage? frame)
    {
    }
}
