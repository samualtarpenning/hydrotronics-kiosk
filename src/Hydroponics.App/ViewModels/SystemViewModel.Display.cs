using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Hydroponics.Core.Actuation;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;
using Hydroponics.Core.Time;

namespace Hydroponics.App.ViewModels;

public partial class SystemRelayChipViewModel : ObservableObject
{
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _modeText = "AUTO";
    [ObservableProperty] private bool _isOn;
}

public partial class SystemHardwareRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _detail = SystemFormat.None;
    [ObservableProperty] private string _pillText = "UNKNOWN";
    [ObservableProperty] private bool _pillOk;
    [ObservableProperty] private bool _pillCritical;
    [ObservableProperty] private bool _pillInfo;
    [ObservableProperty] private bool _pillNone = true;
    [ObservableProperty] private bool _showRelayChips;
}

public partial class SystemNetworkRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _detail = SystemFormat.None;
    [ObservableProperty] private string _pillText = "NO STATUS";
    [ObservableProperty] private bool _pillOk;
    [ObservableProperty] private bool _pillNone = true;
}

public partial class SystemServiceChipViewModel : ObservableObject
{
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private bool _isHealthy;
    [ObservableProperty] private bool _isLive;
}

public partial class SystemViewModel
{
    private DashboardResponse? _dashboard;
    private IReadOnlyList<CalibrationRecordDto> _calibrations = [];
    private readonly Dictionary<Guid, ActuatorDto> _liveActuators = [];
    private SystemStatusDto? _lastStatus;
    private SystemLinkState _lastLink = SystemLinkState.Disconnected;
    private DateTime _lastNowUtc = DateTime.UtcNow;

    public ObservableCollection<SystemRelayChipViewModel> RelayChips { get; } = new();
    public ObservableCollection<SystemServiceChipViewModel> ServiceChips { get; } = new();

    public SystemHardwareRowViewModel RelayController { get; } = new() { Name = "4-Relay Controller", ShowRelayChips = true };
    public SystemHardwareRowViewModel SensorBoard { get; } = new() { Name = "Sensor Board" };
    public SystemHardwareRowViewModel PhProbe { get; } = new() { Name = "Atlas EZO pH Probe" };
    public SystemHardwareRowViewModel CameraDevice { get; } = new() { Name = "Camera · live stream" };

    public SystemNetworkRowViewModel RemoteAccess { get; } = new() { Name = "Remote access" };
    public SystemNetworkRowViewModel ServerUplink { get; } = new() { Name = "Server uplink" };
    public SystemNetworkRowViewModel LocalControllerAp { get; } = new() { Name = "Local controller AP" };
    public SystemNetworkRowViewModel TouchscreenKiosk { get; } = new()
    {
        Name = "Touchscreen kiosk",
        Detail = "800×480 display · local LAN",
        PillText = "NO STATUS",
        PillNone = true
    };

    [ObservableProperty] private string _connectionScopeText = "Local";
    [ObservableProperty] private string _connectionHeroText = "Offline";
    [ObservableProperty] private bool _connectionHeroOk;
    [ObservableProperty] private string _liveUpdatesText = SystemFormat.None;
    [ObservableProperty] private string _transportText = "Local network";

    [ObservableProperty] private string _runtimeHealthText = "UNKNOWN";
    [ObservableProperty] private bool _runtimeHealthOk;
    [ObservableProperty] private bool _runtimeHealthWarning;
    [ObservableProperty] private bool _runtimeHealthCritical;
    [ObservableProperty] private string _runtimeUptimeText = SystemFormat.None;
    [ObservableProperty] private string _runtimeStartedText = SystemFormat.None;
    [ObservableProperty] private string _runtimeAlertsText = SystemFormat.None;
    [ObservableProperty] private bool _runtimeAlertsAmber;

    [ObservableProperty] private string _clockHeroTime = SystemFormat.None;
    [ObservableProperty] private string _clockHeroPeriod = "";
    [ObservableProperty] private string _clockPillText = "NTP SYNCING";
    [ObservableProperty] private bool _clockPillOk;
    [ObservableProperty] private bool _clockPillWarning = true;
    [ObservableProperty] private bool _clockPillManual;
    [ObservableProperty] private string _clockTimezoneText = SystemFormat.None;
    [ObservableProperty] private string _clockSourceText = SystemFormat.None;
    [ObservableProperty] private string _clockLastSyncText = SystemFormat.None;

    [ObservableProperty] private string _serverIpText = SystemFormat.None;
    [ObservableProperty] private string _cpuHeroText = SystemFormat.None;
    [ObservableProperty] private string _cpuHeroUnit = "";
    [ObservableProperty] private string _cpuPillText = "—";
    [ObservableProperty] private bool _cpuPillOk;
    [ObservableProperty] private bool _cpuPillWarning;
    [ObservableProperty] private bool _cpuPillCritical;
    [ObservableProperty] private double _cpuBarPercent;
    [ObservableProperty] private string _cpuLoadText = SystemFormat.None;
    [ObservableProperty] private string _cpuLoadAvgText = SystemFormat.None;

    [ObservableProperty] private string _memoryUsedGbText = SystemFormat.None;
    [ObservableProperty] private string _memoryTotalGbText = "";
    [ObservableProperty] private string _memoryPillText = "—";
    [ObservableProperty] private bool _memoryPillOk;
    [ObservableProperty] private bool _memoryPillWarning;
    [ObservableProperty] private bool _memoryPillCritical;
    [ObservableProperty] private double _memoryBarPercent;
    [ObservableProperty] private string _memoryUsedText = SystemFormat.None;
    [ObservableProperty] private string _memoryFreeText = SystemFormat.None;

    [ObservableProperty] private string _diskUsedGbText = SystemFormat.None;
    [ObservableProperty] private string _diskTotalGbText = "";
    [ObservableProperty] private string _diskPillText = "—";
    [ObservableProperty] private bool _diskPillOk;
    [ObservableProperty] private bool _diskPillWarning;
    [ObservableProperty] private bool _diskPillCritical;
    [ObservableProperty] private double _diskBarPercent;
    [ObservableProperty] private string _diskUsedText = SystemFormat.None;
    [ObservableProperty] private string _diskFreeText = SystemFormat.None;

    [ObservableProperty] private string _hardwareSummaryText = SystemFormat.None;
    [ObservableProperty] private string _lanSummaryText = "LAN";

    public void ApplyDashboardHardware(DashboardResponse dash)
    {
        _dashboard = dash;
        RefreshLayout();
    }

    public void ApplyCalibrations(IReadOnlyList<CalibrationRecordDto>? records)
    {
        _calibrations = records ?? [];
        RefreshLayout();
    }

    public void ApplyLiveActuator(ActuatorDto actuator)
    {
        _liveActuators[actuator.Id] = actuator;
        RefreshLayout();
    }

    public void ApplyLivePh(MetricViewModel ph)
    {
        if (_dashboard is null)
            return;

        var metric = _dashboard.Metrics.FirstOrDefault(item => item.Metric == "ph");
        if (metric is null)
            return;

        metric.Installed = ph.IsInstalled;
        if (!ph.IsInstalled)
        {
            metric.Status = "notInstalled";
            metric.Value = null;
        }
        else if (ph.StatusText == "FAULT" || ph.IsOffline)
        {
            metric.Status = ph.StatusText == "FAULT" ? "fault" : "noData";
            metric.Value = null;
        }

        RefreshLayout();
    }

    internal void RememberStatus(SystemStatusDto? dto, SystemLinkState link, DateTime nowUtc)
    {
        _lastStatus = dto;
        _lastLink = link;
        _lastNowUtc = nowUtc;
        RefreshLayout();
    }

    internal void RefreshLayout()
    {
        RefreshConnectionCard();
        RefreshClockCard();
        RefreshRuntimeCard();
        RefreshHostCards();
        RefreshHardware();
        RefreshNetwork();
    }

    private void RefreshConnectionCard()
    {
        ConnectionScopeText = "Local";
        TransportText = "Local network";
        if (IsSignalConnected)
        {
            ConnectionHeroText = "Connected";
            ConnectionHeroOk = true;
            LiveUpdatesText = _lastLink == SystemLinkState.Stale ? "Stale" : "Live";
        }
        else if (IsSignalBusy)
        {
            ConnectionHeroText = "Connecting";
            ConnectionHeroOk = false;
            LiveUpdatesText = "Connecting";
        }
        else
        {
            ConnectionHeroText = "Offline";
            ConnectionHeroOk = false;
            LiveUpdatesText = "Offline";
        }
    }

    private void RefreshRuntimeCard()
    {
        RuntimeHealthOk = HealthOk;
        RuntimeHealthWarning = HealthWarning;
        RuntimeHealthCritical = HealthCritical;
        RuntimeHealthText = HealthWord;
        VersionText = string.IsNullOrWhiteSpace(VersionText) ? SystemFormat.None : VersionText;
        RuntimeUptimeText = SystemFormat.UptimeLong(_lastStatus?.HostUptimeSeconds ?? _lastStatus?.ServerUptimeSeconds);
        RuntimeStartedText = FormatStartedLong(_lastStatus?.ServerStartedUtc);
        var alerts = _lastStatus?.ActiveAlertCount ?? ActiveAlarmCount;
        if (_lastStatus is null && ActiveAlarmCount == 0)
        {
            RuntimeAlertsText = SystemFormat.None;
            RuntimeAlertsAmber = false;
        }
        else if (alerts <= 0)
        {
            RuntimeAlertsText = "None";
            RuntimeAlertsAmber = false;
        }
        else
        {
            RuntimeAlertsText = alerts == 1 ? "1 unacknowledged" : $"{alerts} unacknowledged";
            RuntimeAlertsAmber = true;
        }
    }

    private void RefreshClockCard()
    {
        if (_clock is not { IsSynced: true })
        {
            ClockHeroTime = SystemFormat.None;
            ClockHeroPeriod = "";
            ClockPillText = "NO CLOCK";
            ClockPillOk = false;
            ClockPillWarning = true;
            ClockPillManual = false;
            ClockTimezoneText = SystemFormat.None;
            ClockSourceText = SystemFormat.None;
            ClockLastSyncText = SystemFormat.None;
            return;
        }

        var now = _clock.DisplayNow;
        ClockHeroTime = now.ToString("h:mm:ss", CultureInfo.InvariantCulture);
        ClockHeroPeriod = now.ToString("tt", CultureInfo.InvariantCulture) + " " + ZoneAbbrev(_clock.TimeZoneId);
        ClockTimezoneText = $"{_clock.TimeZoneId} · {DisplayTime.FormatOffset(TimeSpan.FromSeconds(_clock.UtcOffsetSeconds))}";
        var manual = !_clock.NtpEnabled || string.Equals(_clock.TimeSource, "manual", StringComparison.OrdinalIgnoreCase);
        if (manual)
        {
            ClockPillText = "MANUAL";
            ClockPillOk = false;
            ClockPillWarning = false;
            ClockPillManual = true;
            ClockSourceText = "Manual";
        }
        else if (_clock.NtpSynced)
        {
            ClockPillText = "NTP SYNCED";
            ClockPillOk = true;
            ClockPillWarning = false;
            ClockPillManual = false;
            ClockSourceText = "NTP · automatic";
        }
        else
        {
            ClockPillText = "NTP SYNCING";
            ClockPillOk = false;
            ClockPillWarning = true;
            ClockPillManual = false;
            ClockSourceText = "NTP · automatic";
        }

        ClockLastSyncText = now.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
    }

    private void RefreshHostCards()
    {
        var dto = _lastStatus;
        ServerIpText = dto?.IpAddresses is { Count: > 0 } ? dto.IpAddresses[0] : SystemFormat.None;

        var tempF = SystemFormat.ToF(dto?.CpuTempC);
        CpuHeroText = tempF is null ? SystemFormat.None : tempF.Value.ToString("0.0", CultureInfo.InvariantCulture);
        CpuHeroUnit = tempF is null ? "" : "°F";
        CpuBarPercent = dto?.CpuLoadPercent ?? 0;
        CpuLoadText = dto?.CpuLoadPercent is double load ? $"{load:0}%" : SystemFormat.None;
        CpuLoadAvgText = dto?.Load1m is double avg ? avg.ToString("0.00", CultureInfo.InvariantCulture) : SystemFormat.None;
        SetHostPill(CpuCritical, CpuWarning, dto?.CpuTempC is not null, out var cpuText, out var cpuOk, out var cpuWarn, out var cpuCrit);
        CpuPillText = cpuText;
        CpuPillOk = cpuOk;
        CpuPillWarning = cpuWarn;
        CpuPillCritical = cpuCrit;

        if (dto?.MemoryTotalMb is double totalMb && dto.MemoryUsedPercent is double usedPercent)
        {
            var usedGb = totalMb * usedPercent / 100.0 / 1024.0;
            var totalGb = totalMb / 1024.0;
            MemoryUsedGbText = usedGb.ToString("0.00", CultureInfo.InvariantCulture);
            MemoryTotalGbText = "/ " + totalGb.ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            MemoryBarPercent = usedPercent;
            MemoryUsedText = $"{usedPercent:0.0}%";
            MemoryFreeText = ((totalMb - totalMb * usedPercent / 100.0) / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            MemoryPillOk = !HostDim && usedPercent < 85;
            MemoryPillWarning = !HostDim && usedPercent is >= 85 and < 95;
            MemoryPillCritical = !HostDim && usedPercent >= 95;
            MemoryPillText = HostDim ? "—" : MemoryPillCritical ? "HIGH" : MemoryPillWarning ? "HIGH" : "OK";
        }
        else
        {
            MemoryUsedGbText = SystemFormat.None;
            MemoryTotalGbText = "";
            MemoryBarPercent = 0;
            MemoryUsedText = SystemFormat.None;
            MemoryFreeText = SystemFormat.None;
            MemoryPillOk = MemoryPillWarning = MemoryPillCritical = false;
            MemoryPillText = "—";
        }

        if (dto?.DiskFreeGb is double freeGb)
        {
            double? usedPercentDisk = dto.DiskUsedPercent;
            double? totalGb = usedPercentDisk is double used and < 100
                ? freeGb / (1 - used / 100.0)
                : null;
            var usedGb = totalGb is double total ? total - freeGb : (double?)null;
            DiskUsedGbText = usedGb is double usedValue ? usedValue.ToString("0.0", CultureInfo.InvariantCulture) : freeGb.ToString("0.0", CultureInfo.InvariantCulture);
            DiskTotalGbText = totalGb is double totalValue ? "/ " + totalValue.ToString("0.0", CultureInfo.InvariantCulture) + " GB" : "GB free";
            DiskBarPercent = usedPercentDisk ?? 0;
            DiskUsedText = usedPercentDisk is double usedPct ? $"{usedPct:0.0}%" : SystemFormat.None;
            DiskFreeText = freeGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            DiskPillCritical = DiskCritical || DiskReadOnly;
            DiskPillWarning = DiskWarning;
            DiskPillOk = !HostDim && !DiskPillCritical && !DiskPillWarning;
            DiskPillText = HostDim ? "—" : DiskReadOnly ? "READ-ONLY" : DiskPillCritical ? "FULL" : DiskPillWarning ? "LOW" : "OK";
        }
        else
        {
            DiskUsedGbText = SystemFormat.None;
            DiskTotalGbText = "";
            DiskBarPercent = 0;
            DiskUsedText = SystemFormat.None;
            DiskFreeText = SystemFormat.None;
            DiskPillOk = DiskPillWarning = DiskPillCritical = false;
            DiskPillText = "—";
        }
    }

    private void RefreshHardware()
    {
        var devices = _lastStatus?.Devices ?? [];
        var relay = devices.FirstOrDefault(device => string.Equals(device.Role, "relay", StringComparison.OrdinalIgnoreCase));
        var sensor = devices.FirstOrDefault(device => string.Equals(device.Role, "sensor", StringComparison.OrdinalIgnoreCase));
        var now = _lastNowUtc;

        FillDevice(RelayController, "4-Relay Controller", relay, now, RelayDetail(relay, now));
        FillDevice(SensorBoard, "Sensor Board", sensor, now, SensorDetail(sensor, now));
        FillPhProbe();
        FillCamera();
        FillRelayChips();

        var rows = new[] { RelayController, SensorBoard, PhProbe, CameraDevice };
        var known = rows.Count(row => row.PillText is not "NOT INSTALLED");
        var online = rows.Count(row => row.PillOk || row.PillInfo);
        var relaysOnline = RelayChips.Count(chip => RelayController.PillOk);
        var relayTotal = RelayChips.Count;
        HardwareSummaryText = known == 0
            ? SystemFormat.None
            : $"{online} of {known} online · {relaysOnline} of {relayTotal} relays online";
    }

    private void FillRelayChips()
    {
        RelayChips.Clear();
        foreach (var actuator in CurrentActuators())
        {
            var name = ShortActuatorName(actuator);
            RelayChips.Add(new SystemRelayChipViewModel
            {
                Label = $"{name} {(actuator.On ? "ON" : "OFF")}",
                ModeText = actuator.Mode == "manual" ? "MANUAL" : "AUTO",
                IsOn = actuator.On
            });
        }
    }

    private IEnumerable<ActuatorDto> CurrentActuators()
    {
        var source = _dashboard?.Actuators ?? [];
        foreach (var actuator in source.OrderBy(item => item.RelayIndex))
        {
            yield return _liveActuators.TryGetValue(actuator.Id, out var live) ? live : actuator;
        }
    }

    private void FillPhProbe()
    {
        var metric = _dashboard?.Metrics.FirstOrDefault(item => item.Metric == "ph");
        if (metric is null)
        {
            SetHardwarePill(PhProbe, "UNKNOWN", none: true);
            PhProbe.Detail = SystemFormat.None;
            return;
        }

        if (!metric.Installed || metric.Status == "notInstalled")
        {
            SetHardwarePill(PhProbe, "NOT INSTALLED", none: true);
            PhProbe.Detail = "Not installed";
            return;
        }

        var valid = metric.Value is not null && metric.Status is not ("fault" or "noData" or "offline" or "stale");
        if (!valid)
        {
            SetHardwarePill(PhProbe, "FAULT", critical: true);
            PhProbe.Detail = "No valid reading" + CalibrationSuffix();
            return;
        }

        SetHardwarePill(PhProbe, "OK", ok: true);
        PhProbe.Detail = metric.Value!.Value.ToString("0.00", CultureInfo.InvariantCulture) + " pH" + CalibrationSuffix();
    }

    private string CalibrationSuffix()
    {
        var latest = _calibrations
            .Where(record => record.Metric is null || record.Metric.Equals("ph", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(record => record.PerformedUtc ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        if (latest?.NextDueUtc is DateTimeOffset due)
        {
            var shown = _clock is null ? due.ToLocalTime() : _clock.ToDisplay(due);
            return " · due " + shown.ToString("MMM d", CultureInfo.InvariantCulture);
        }

        if (latest?.PerformedUtc is DateTimeOffset performed)
        {
            var shown = _clock is null ? performed.ToLocalTime() : _clock.ToDisplay(performed);
            return " · calibrated " + shown.ToString("MMM d", CultureInfo.InvariantCulture);
        }

        return "";
    }

    private void FillCamera()
    {
        var diagnostic = _cameraDiagnostic;
        if (string.IsNullOrWhiteSpace(diagnostic) || diagnostic == SystemFormat.None)
        {
            SetHardwarePill(CameraDevice, "NO STATUS", none: true);
            CameraDevice.Detail = SystemFormat.None;
            return;
        }

        if (diagnostic.Contains("offline", StringComparison.OrdinalIgnoreCase)
            || diagnostic.Contains("unavailable", StringComparison.OrdinalIgnoreCase))
        {
            SetHardwarePill(CameraDevice, "OFFLINE", none: true);
            CameraDevice.Detail = diagnostic;
            return;
        }

        if (diagnostic.Contains("Live", StringComparison.OrdinalIgnoreCase)
            || diagnostic.Contains("idle", StringComparison.OrdinalIgnoreCase)
            || diagnostic.Contains("Connecting", StringComparison.OrdinalIgnoreCase))
        {
            SetHardwarePill(CameraDevice, diagnostic.Contains("Live", StringComparison.OrdinalIgnoreCase) ? "STREAM READY" : "STREAM READY", info: true);
            CameraDevice.Detail = diagnostic;
            return;
        }

        SetHardwarePill(CameraDevice, "NO STATUS", none: true);
        CameraDevice.Detail = diagnostic;
    }

    private void RefreshNetwork()
    {
        var dto = _lastStatus;
        var ip = dto?.IpAddresses?.FirstOrDefault();
        LanSummaryText = LanFromIp(ip);

        RemoteAccess.Detail = "Local kiosk · HTTP";
        if (IsSignalConnected)
            SetNetworkPill(RemoteAccess, "CONNECTED", ok: true);
        else if (IsSignalBusy)
            SetNetworkPill(RemoteAccess, "CONNECTING", none: true);
        else
            SetNetworkPill(RemoteAccess, "OFFLINE", none: true);

        var uplinkParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ip))
            uplinkParts.Add(ip);
        if (!string.IsNullOrWhiteSpace(dto?.WifiSsid))
            uplinkParts.Add(dto!.WifiSsid!);
        if (dto?.WifiSignalDbm is not null)
            uplinkParts.Add(SystemFormat.Dbm(dto.WifiSignalDbm));
        ServerUplink.Detail = uplinkParts.Count == 0 ? SystemFormat.None : string.Join(" · ", uplinkParts);
        if (IsSignalConnected && dto is not null)
            SetNetworkPill(ServerUplink, "CONNECTED", ok: true);
        else
            SetNetworkPill(ServerUplink, IsSignalBusy ? "CONNECTING" : "OFFLINE", none: true);

        LocalControllerAp.Detail = "Status not available";
        SetNetworkPill(LocalControllerAp, "NO STATUS", none: true);

        TouchscreenKiosk.Detail = "800×480 display · local LAN";
        SetNetworkPill(TouchscreenKiosk, "NO STATUS", none: true);

        ServiceChips.Clear();
        var services = dto?.Services ?? [];
        var timers = services.FirstOrDefault(service => string.Equals(service.Name, "timers", StringComparison.OrdinalIgnoreCase));
        var shown = timers ?? services.FirstOrDefault();
        if (shown is not null)
        {
            var healthy = shown.Status == "running";
            ServiceChips.Add(new SystemServiceChipViewModel
            {
                Text = FriendlyService(shown.Name) + " · " + (healthy ? "Healthy" : shown.Status == "degraded" ? "Degraded" : shown.Status == "stopped" ? "Stopped" : SystemFormat.None),
                IsHealthy = healthy
            });
        }

        ServiceChips.Add(new SystemServiceChipViewModel
        {
            Text = "Live updates · " + LiveUpdatesText,
            IsLive = IsSignalConnected,
            IsHealthy = IsSignalConnected
        });
    }

    private string RelayDetail(SystemDeviceDto? relay, DateTime now)
    {
        var name = string.IsNullOrWhiteSpace(relay?.Name) ? "Garden Relays" : relay!.Name!;
        if (name.Contains("tent", StringComparison.OrdinalIgnoreCase))
            name = "Garden Relays";
        var age = relay?.LastSeenUtc is null ? SystemFormat.None : "heartbeat " + SystemFormat.Age(relay.LastSeenUtc, now);
        return name + " · " + age;
    }

    private string SensorDetail(SystemDeviceDto? sensor, DateTime now)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(sensor?.IpAddress))
            parts.Add(sensor!.IpAddress!);
        var sensors = InstalledSensorNames();
        if (sensors.Count > 0)
            parts.Add(string.Join(" + ", sensors));
        if (sensor?.LastSeenUtc is not null)
            parts.Add(SystemFormat.Age(sensor.LastSeenUtc, now));
        if (sensor?.WifiSignalDbm is not null)
            parts.Add(SystemFormat.Dbm(sensor.WifiSignalDbm));
        return parts.Count == 0 ? SystemFormat.None : string.Join(" · ", parts);
    }

    private List<string> InstalledSensorNames()
    {
        var names = new List<string>();
        var metrics = _dashboard?.Metrics;
        if (metrics is null)
            return names;
        if (metrics.Any(metric => metric.Metric is "temperature" or "humidity" && metric.Installed))
            names.Add("Air temp + humidity");
        if (metrics.Any(metric => metric.Metric == "airQuality" && metric.Installed))
            names.Add("Air quality");
        return names;
    }

    private void FillDevice(SystemHardwareRowViewModel row, string fallbackName, SystemDeviceDto? device, DateTime now, string detail)
    {
        row.Name = fallbackName;
        row.Detail = detail;
        if (device?.Online == true && _lastLink != SystemLinkState.Disconnected)
            SetHardwarePill(row, "ONLINE", ok: true);
        else if (device?.Online == false)
            SetHardwarePill(row, "OFFLINE", none: true);
        else
            SetHardwarePill(row, "UNKNOWN", none: true);
    }

    private static void SetHardwarePill(SystemHardwareRowViewModel row, string text, bool ok = false, bool critical = false, bool info = false, bool none = false)
    {
        row.PillText = text;
        row.PillOk = ok;
        row.PillCritical = critical;
        row.PillInfo = info;
        row.PillNone = none || (!ok && !critical && !info);
    }

    private static void SetNetworkPill(SystemNetworkRowViewModel row, string text, bool ok = false, bool none = false)
    {
        row.PillText = text;
        row.PillOk = ok;
        row.PillNone = none || !ok;
    }

    private static void SetHostPill(bool critical, bool warning, bool hasValue, out string text, out bool ok, out bool warn, out bool crit)
    {
        crit = critical;
        warn = warning;
        ok = hasValue && !critical && !warning;
        text = crit ? "HOT" : warn ? "WARN" : ok ? "OK" : "—";
    }

    private string FormatStartedLong(DateTime? utc)
    {
        if (utc is null)
            return SystemFormat.None;
        var shown = _clock is null ? utc.Value.ToLocalTime() : _clock.ToDisplay(utc.Value).DateTime;
        return shown.ToString("MMM d · h:mm tt", CultureInfo.InvariantCulture);
    }

    private static string ZoneAbbrev(string? zoneId) => zoneId switch
    {
        "America/Chicago" => "CT",
        "America/New_York" => "ET",
        "America/Denver" => "MT",
        "America/Los_Angeles" => "PT",
        "America/Phoenix" => "MST",
        "America/Anchorage" => "AKT",
        "Pacific/Honolulu" => "HT",
        "UTC" or "Etc/UTC" => "UTC",
        _ => ""
    };

    private static string LanFromIp(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return "LAN";
        var parts = ip.Split('.');
        return parts.Length == 4 ? $"LAN {parts[0]}.{parts[1]}.{parts[2]}.0/24" : "LAN " + ip;
    }

    private static string FriendlyService(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "timers" => "TimersService",
        "polling" => "Polling",
        "aggregation" => "Aggregation",
        "scheduler" => "Scheduler",
        "automation" => "Automation",
        null or "" => SystemFormat.None,
        _ => char.ToUpperInvariant(name![0]) + name[1..]
    };

    private static string ShortActuatorName(ActuatorDto actuator) => ActuatorKinds.Canonical(actuator.Kind) switch
    {
        ActuatorKinds.Light => "Lights",
        ActuatorKinds.Pump => "Pump",
        ActuatorKinds.Fan => "Fan",
        ActuatorKinds.Exhaust => "Exhaust",
        _ => string.IsNullOrWhiteSpace(actuator.Name) ? actuator.Kind : actuator.Name
    };
}
