using HydrotronicsKiosk.Models;

namespace HydrotronicsKiosk.Services;

/// <summary>
/// Readings and commands for the strawberry tower.
/// A later build will call the server Pi. This one does not open a connection.
/// </summary>
public interface IGardenClient : IDisposable
{
    GardenSnapshot Current { get; }

    event EventHandler<GardenSnapshot>? SnapshotChanged;

    void Start();

    void WaterLevel(string levelId);

    void StopPump();

    void SetLight(string levelId, bool on);
}
