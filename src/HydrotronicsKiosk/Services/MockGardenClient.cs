using HydrotronicsKiosk.Models;

namespace HydrotronicsKiosk.Services;

/// <summary>
/// Sample garden. Moisture dries on its own, the clock advances, and the pump
/// can be turned on and off. It never calls the network.
/// </summary>
public sealed class MockGardenClient : IGardenClient
{
    private readonly object _gate = new();
    private readonly MutableLevel[] _levels;
    private readonly CancellationTokenSource _cts = new();
    private double _reservoir = 64;
    private string? _pumpLevelId;
    private Task? _loop;

    public MockGardenClient()
    {
        var now = DateTimeOffset.Now;
        _levels =
        [
            new MutableLevel("crown", "Crown", 4, 78, now.AddHours(-2), false),
            new MutableLevel("upper", "Upper", 3, 63, now.AddHours(-3), false),
            new MutableLevel("mid", "Mid", 2, 48, now.AddHours(-5), true),
            new MutableLevel("base", "Base", 1, 27, now.AddHours(-6), false),
        ];
        Current = Build(now);
    }

    public GardenSnapshot Current { get; private set; }

    public event EventHandler<GardenSnapshot>? SnapshotChanged;

    public void Start()
    {
        _loop ??= Task.Run(() => Loop(_cts.Token));
    }

    public void WaterLevel(string levelId) => Change(() =>
    {
        var level = Find(levelId);
        if (level is null)
            return;
        _pumpLevelId = levelId;
        level.LastWatered = DateTimeOffset.Now;
    });

    public void StopPump() => Change(() => _pumpLevelId = null);

    public void SetLight(string levelId, bool on) => Change(() =>
    {
        var level = Find(levelId);
        if (level is not null)
            level.LightOn = on;
    });

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        _cts.Dispose();
    }

    private async Task Loop(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(ct))
                Tick();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Tick() => Change(() =>
    {
        foreach (var level in _levels)
        {
            var watering = _pumpLevelId == level.Id;
            var delta = watering ? 0.7 : -0.045;
            delta += (Random.Shared.NextDouble() - 0.48) * 0.03;
            level.Moisture = Math.Clamp(level.Moisture + delta, 0, 100);
            if (watering && level.Moisture >= 96)
                _pumpLevelId = null;
        }

        _reservoir = _pumpLevelId is null
            ? Math.Clamp(_reservoir + (Random.Shared.NextDouble() - 0.5) * 0.02, 0, 100)
            : Math.Clamp(_reservoir - 0.05, 8, 100);
    });

    private void Change(Action mutate)
    {
        GardenSnapshot snapshot;
        lock (_gate)
        {
            mutate();
            snapshot = Current = Build(DateTimeOffset.Now);
        }

        SnapshotChanged?.Invoke(this, snapshot);
    }

    private MutableLevel? Find(string levelId)
    {
        foreach (var level in _levels)
        {
            if (level.Id == levelId)
                return level;
        }

        return null;
    }

    private GardenSnapshot Build(DateTimeOffset now)
    {
        var levels = new List<PlantingLevel>(_levels.Length);
        foreach (var level in _levels)
        {
            levels.Add(new PlantingLevel(
                level.Id,
                level.Name,
                level.Tier,
                level.Moisture,
                level.LastWatered,
                level.LightOn,
                _pumpLevelId == level.Id));
        }

        var feeding = levels.FirstOrDefault(level => level.Watering);
        var lightsOn = levels.Count(level => level.LightOn);
        var reservoir = new ReservoirState( _reservoir, 18, feeding is not null, feeding?.Name);
        var nodes = new EspNode[]
        {
            new("tower", "Tower sensors", true, "4 probes reporting"),
            new("reservoir", "Reservoir and pump", true, feeding is null ? "Pump is off" : $"Pump feeding {feeding.Name}"),
            new("lights", "Lights", true, lightsOn == 0 ? "All lights off" : $"{lightsOn} of 4 lights on"),
        };

        return new GardenSnapshot(now, levels, nodes, reservoir);
    }

    private sealed class MutableLevel(
        string id,
        string name,
        int tier,
        double moisture,
        DateTimeOffset lastWatered,
        bool lightOn)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public int Tier { get; } = tier;
        public double Moisture { get; set; } = moisture;
        public DateTimeOffset LastWatered { get; set; } = lastWatered;
        public bool LightOn { get; set; } = lightOn;
    }
}
