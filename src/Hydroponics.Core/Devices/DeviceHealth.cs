namespace Hydroponics.Core.Devices;

public enum DeviceRole
{
    /// <summary>ESP8266 node that reads sensors. Today that is the DHT11 (temperature and humidity).</summary>
    Sensor = 0,

    /// <summary>ESP8266 node that drives the relay outputs.</summary>
    Relay = 1
}

public sealed class DeviceNodeHealth
{
    public required string Id { get; init; }

    public DeviceRole Role { get; init; }

    public bool Online { get; init; }

    public DateTimeOffset? LastSeen { get; init; }

    public string? FirmwareVersion { get; init; }

    public int? WifiRssiDbm { get; init; }

    public long? FreeHeapBytes { get; init; }

    /// <summary>Metric or actuator ids this node is actually reporting. Absent metrics are not zero.</summary>
    public List<string> ReportedChannels { get; init; } = [];
}

public sealed class DeviceHealthReport
{
    public DateTimeOffset Timestamp { get; init; }

    public List<DeviceNodeHealth> Nodes { get; init; } = [];
}
