using Avalonia.Threading;

namespace Hydroponics.App.Threading;

public sealed class AvaloniaUiThread : IUiThread
{
    public void Post(Action action)
    {
        var dispatcher = Dispatcher.UIThread;
        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.Post(action);
    }
}
