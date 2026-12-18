using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hydroponics.App.Boot;

/// <summary>
/// The designer's 800×480 ready sequence: 70 frames, 40 ms each, played once.
/// Frames are embedded so a published linux-arm64 build carries them.
/// </summary>
public static class ReadyFrames
{
    public const int Count = 70;
    public const int FrameMilliseconds = 40;
    public const int Width = 800;
    public const int Height = 480;

    public static Bitmap Load(int index)
    {
        if ((uint)index >= Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var uri = new Uri($"avares://Hydroponics.App/Assets/Boot/ready-{index:000}.png");
        using var stream = AssetLoader.Open(uri);
        return new Bitmap(stream);
    }
}
