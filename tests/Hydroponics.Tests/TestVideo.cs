using Hydroponics.ApiClient.Camera;
using Hydroponics.ApiClient.Mock;
using Hydroponics.App.Threading;
using Hydroponics.App.Video;
using Hydroponics.App.ViewModels;
using Hydroponics.Core.Time;

namespace Hydroponics.Tests;

internal static class TestVideo
{
    public static VideoViewModel Create(TopBarViewModel chrome, MockHydroponicsApi? api = null) =>
        new(
            chrome,
            api ?? new MockHydroponicsApi(),
            new MockCameraStreamClient(),
            new InlineUiThread(),
            new NullVideoFrameDecoder(),
            new ServerClock());
}
