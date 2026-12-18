namespace Hydroponics.Core.Readings;

public enum ReadingQuality
{
    /// <summary>A sensor reported this value.</summary>
    Ok = 0,

    /// <summary>Computed from other readings (VPD from temperature and humidity).</summary>
    Derived = 1,

    /// <summary>The sensor is installed but this sample has no value. Distinct from <see cref="NotInstalled"/>.</summary>
    NoData = 2,

    /// <summary>A value exists but is older than the backend's stale threshold.</summary>
    Stale = 3,

    /// <summary>The sensor is present but the sample failed plausibility checks.</summary>
    Fault = 4,

    /// <summary>No sensor is installed for this metric. The UI says "Not installed", not "No data" or "Fault".</summary>
    NotInstalled = 5
}
