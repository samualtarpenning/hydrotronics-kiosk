using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hydroponics.App.Boot;

/// <summary>
/// The 50-frame loading loop shared with Plymouth. Frame 0 is the handover pose:
/// arc head at 12 o'clock, liquid near 60%.
/// </summary>
public static class LoadingFrames
{
    public const int Count = 50;
    public const int FrameMilliseconds = 40;
    public const int Width = 800;
    public const int Height = 480;

    public static Bitmap LoadReady()
    {
        var uri = new Uri("avares://Hydroponics.App/Assets/Boot/loading/ready.png");
        using var stream = AssetLoader.Open(uri);
        return new Bitmap(stream);
    }

    public static Bitmap Load(int index)
    {
        if ((uint)index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var uri = new Uri($"avares://Hydroponics.App/Assets/Boot/loading/loading-{index:000}.png");
        using var stream = AssetLoader.Open(uri);
        return new Bitmap(stream);
    }
}
