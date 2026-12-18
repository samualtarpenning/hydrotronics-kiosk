namespace Hydroponics.Core.Devices;

public sealed class SystemStatusDto
{
    public string? OverallHealth { get; set; }           // ok | warning | critical
    public List<string>? HealthReasons { get; set; }
    public string? ServerVersion { get; set; }
    public DateTime? ServerStartedUtc { get; set; }
    public double? ServerUptimeSeconds { get; set; }
    public string? Hostname { get; set; }
    public double? HostUptimeSeconds { get; set; }
    public List<string>? IpAddresses { get; set; }
    public string? WifiSsid { get; set; }
    public int? WifiSignalDbm { get; set; }
    public double? CpuTempC { get; set; }
    public bool? CpuThrottled { get; set; }
    public bool? UnderVoltage { get; set; }
    public bool? UnderVoltageSinceBoot { get; set; }
    public double? CpuLoadPercent { get; set; }
    public double? Load1m { get; set; }
    public double? MemoryUsedPercent { get; set; }
    public double? MemoryTotalMb { get; set; }
    public double? DiskFreeGb { get; set; }
    public double? DiskUsedPercent { get; set; }
    public bool? FilesystemReadOnly { get; set; }
    public DateTime? HostMetricsCollectedUtc { get; set; }
    public bool? HostMetricsStale { get; set; }
    public string? PiModel { get; set; }
    public string? OsVersion { get; set; }
    public int? FanRpm { get; set; }
    public double? SupplyVolts { get; set; }
    public string? ThrottledFlags { get; set; }
    public double? DatabaseSizeMb { get; set; }
    public bool? ClockSynced { get; set; }

    /// <summary>Optional server clock. Absent on backends older than the v1.1.0 time contract.</summary>
    public Contract.SystemTimeDto? Time { get; set; }
    public DateTime? LastSensorReadingUtc { get; set; }
    public int? ActiveAlertCount { get; set; }
    public List<SystemDeviceDto>? Devices { get; set; }
    public List<SystemServiceDto>? Services { get; set; }
}

public sealed class SystemDeviceDto
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Role { get; set; }                    // sensor | relay
    public bool? Online { get; set; }
    public DateTime? LastSeenUtc { get; set; }
    public int? WifiSignalDbm { get; set; }
    public double? UptimeSeconds { get; set; }
    public string? FirmwareVersion { get; set; }
    public string? IpAddress { get; set; }
}

public sealed class SystemServiceDto
{
    public string? Name { get; set; }
    public string? Status { get; set; }                  // running | degraded | stopped
    public DateTime? LastRunUtc { get; set; }
    public string? LastError { get; set; }
}

public enum SystemLinkState { Live, Stale, Disconnected }

