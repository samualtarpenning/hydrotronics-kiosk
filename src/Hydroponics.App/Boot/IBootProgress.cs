using Hydroponics.Core.Connection;

namespace Hydroponics.App.Boot;

/// <summary>Startup facts the boot view uses to choose status text and Ready.</summary>
public interface IBootProgress
{
    LiveConnectionState LiveState { get; }

    bool HasFirstData { get; }

    string ServerVersionText { get; }

    event EventHandler? Changed;
}
