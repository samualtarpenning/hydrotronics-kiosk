using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hydroponics.App.Navigation;
using Hydroponics.Core.Connection;
using Hydroponics.Core.Devices;

namespace Hydroponics.App.ViewModels;

/// <summary>Display formatting shared by the System view. Null always becomes "—".</summary>
public static class SystemFormat
{
    public const string None = "—";

    public static string Age(DateTime? utc, DateTime nowUtc)
    {
        if (utc is null) return None;
        var s = Math.Max(0, (nowUtc - utc.Value).TotalSeconds);
        if (s < 90) return $"{(int)s} s ago";
        if (s < 5400) return $"{(int)(s / 60)} min ago";
        if (s < 172800) return $"{(int)(s / 3600)} h ago";
        return $"{(int)(s / 86400)} d ago";
    }

    public static string Uptime(double? seconds)
    {
        if (seconds is null) return None;
        var t = TimeSpan.FromSeconds(seconds.Value);
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays} d {t.Hours} h";
        if (t.TotalHours >= 1) return $"{t.Hours} h {t.Minutes} min";
        return $"{t.Minutes} min";
    }

    /// <summary>Compact uptime for the server uptime tile caption: largest unit only ("4 h", "120 d", "35 min").</summary>
    public static string UptimeShort(double? seconds)
    {
        if (seconds is null) return None;
        var t = TimeSpan.FromSeconds(seconds.Value);
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays} d";
        if (t.TotalHours >= 1) return $"{t.Hours} h";
        return $"{t.Minutes} min";
    }

    public static string Dbm(int? dbm) => dbm is null ? None : dbm.Value.ToString(CultureInfo.InvariantCulture).Replace("-", "−") + " dBm";
    public static double? ToF(double? c) => c is null ? null : c.Value * 9 / 5 + 32;
}

public partial class SystemNodeViewModel : ObservableObject
{
    [ObservableProperty] private string _name = SystemFormat.None;
    [ObservableProperty] private string _roleText = "";
    [ObservableProperty] private string _stateText = "UNKNOWN";
    [ObservableProperty] private string _lastSeenText = SystemFormat.None;
    [ObservableProperty] private string _wifiText = SystemFormat.None;
    [ObservableProperty] private bool _isOnline;
    [ObservableProperty] private bool _isOffline;
    [ObservableProperty] private bool _isUnknown = true;
    /// <summary>Stale link: show the last known state, dimmed ("LAST: ONLINE").</summary>
    [ObservableProperty] private bool _isLastKnown;
    [ObservableProperty] private bool _wifiWeak;

    // Details
    [ObservableProperty] private string _detailText = "";
}

public partial class SystemServiceViewModel : ObservableObject
{
    [ObservableProperty] private string _name = SystemFormat.None;
    [ObservableProperty] private string _statusText = SystemFormat.None;
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isDegraded;
    [ObservableProperty] private bool _isStopped;
}

public partial class SystemDetailRowViewModel : ObservableObject
{
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _value = SystemFormat.None;
}

public partial class SystemViewModel : ObservableObject
{
    // Stale when no update for 3 missed pushes (30 s).
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(30);

    [ObservableProperty] private string _updatedText = "No data yet";
    [ObservableProperty] private bool _isLive;
    [ObservableProperty] private bool _isStale;
    [ObservableProperty] private bool _isDisconnected = true;
    /// <summary>Header status dot. Green only while SignalR is connected.</summary>
    [ObservableProperty] private bool _isSignalConnected;
    [ObservableProperty] private bool _isSignalBusy;
    [ObservableProperty] private bool _isSignalOffline = true;
    /// <summary>Link is live but the server reports hostMetricsStale: host tiles greyed, last good values + age.</summary>
    [ObservableProperty] private bool _isHostStale;
    /// <summary>Grey the host tiles (CPU, disk, uptime): link stale or host metrics stale.</summary>
    [ObservableProperty] private bool _hostDim;
    [ObservableProperty] private bool _isLiveClean;

    // Health banner. "lastKnown" = stale link, values dimmed.
    [ObservableProperty] private string _healthWord = "NO DATA";
    [ObservableProperty] private string _reasonLine1 = "Waiting for the first status update.";
    [ObservableProperty] private string _reasonLine2 = "";
    [ObservableProperty] private bool _healthOk;
    [ObservableProperty] private bool _healthWarning;
    [ObservableProperty] private bool _healthCritical;
    [ObservableProperty] private bool _healthUnknown = true;

    public ObservableCollection<SystemNodeViewModel> Nodes { get; } = new();

    [ObservableProperty] private string _lastReadingText = SystemFormat.None;
    [ObservableProperty] private string _lastReadingUnit = "";
    [ObservableProperty] private string _lastReadingSub = "";
    [ObservableProperty] private bool _lastReadingOk;
    [ObservableProperty] private bool _lastReadingCritical;

    [ObservableProperty] private string _cpuTempText = SystemFormat.None;
    [ObservableProperty] private string _cpuTempUnit = "";
    [ObservableProperty] private string _cpuSub = "";
    [ObservableProperty] private string _cpuFlagText = "";
    [ObservableProperty] private bool _cpuHasFlag;
    [ObservableProperty] private bool _cpuWarning;
    [ObservableProperty] private bool _cpuCritical;
    [ObservableProperty] private bool _cpuFlagCritical;

    [ObservableProperty] private string _diskText = SystemFormat.None;
    [ObservableProperty] private string _diskUnit = "";
    [ObservableProperty] private string _diskSub = "";
    [ObservableProperty] private string _diskFlagText = "";
    [ObservableProperty] private bool _diskHasFlag;
    [ObservableProperty] private bool _diskWarning;
    [ObservableProperty] private bool _diskCritical;
    [ObservableProperty] private bool _diskReadOnly;
    [ObservableProperty] private bool _diskPillVisible;

    [ObservableProperty] private string _serverUptimeText = SystemFormat.None;
    [ObservableProperty] private string _uptimeSub = "";

    public ObservableCollection<SystemDetailRowViewModel> DetailRows { get; } = new();
    public ObservableCollection<SystemDetailRowViewModel> DetailRowsRight { get; } = new();
    public ObservableCollection<SystemNodeViewModel> DetailDevices { get; } = new();
    public ObservableCollection<SystemServiceViewModel> Services { get; } = new();
    [ObservableProperty] private string _servicesSummary = SystemFormat.None;
    /// <summary>Optional host facts (model, OS, fan, supply voltage, throttle flags), only those present.</summary>
    [ObservableProperty] private string _detailFooter = "";

    // Collapsed Details summary line
    [ObservableProperty] private string _sumCpuLoad = SystemFormat.None;
    [ObservableProperty] private string _sumMemory = SystemFormat.None;
    [ObservableProperty] private string _sumDatabase = SystemFormat.None;
    [ObservableProperty] private string _cpuLoadSub = "";
    [ObservableProperty] private string _memorySub = "";
    [ObservableProperty] private string _networkText = SystemFormat.None;
    [ObservableProperty] private string _networkIpText = "IP unavailable";
    [ObservableProperty] private string _versionText = SystemFormat.None;
    [ObservableProperty] private string _alertCountText = "No data";
    [ObservableProperty] private string _alertDetails = "No data";

    [ObservableProperty] private string _clockText = "9:27 PM";
    [ObservableProperty] private int _activeAlarmCount = 2;
    [ObservableProperty] private bool _hasActiveAlarms = true;

    public INavigationService? Navigation { get; set; }

    [RelayCommand] private void NavigateHome() => Navigation?.Navigate(NavigationKeys.Home);
    [RelayCommand] private void NavigateTrends() => Navigation?.Navigate(NavigationKeys.Trends);
    [RelayCommand] private void NavigateControls() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void NavigateAlarms() => Navigation?.Navigate(NavigationKeys.Alarms);

    /// <summary>
    /// Header status dot. A healthy HTTP payload does not turn this green; only SignalR <see cref="LiveConnectionState.Connected"/> does.
    /// </summary>
    public void ApplyLiveConnection(LiveConnectionState state)
    {
        IsSignalConnected = state == LiveConnectionState.Connected;
        IsSignalBusy = state is LiveConnectionState.Connecting or LiveConnectionState.Reconnecting;
        IsSignalOffline = state == LiveConnectionState.Disconnected;
    }

    /// <summary>Maps a status payload to display text. nowUtc is the UI clock; lastUpdateUtc is when the payload arrived.</summary>
    public void Apply(SystemStatusDto? dto, SystemLinkState link, DateTime nowUtc, DateTime? lastUpdateUtc)
    {
        bool dim = link != SystemLinkState.Live;
        bool hostStale = link == SystemLinkState.Live && dto?.HostMetricsStale == true;
        bool hostDim = dim || hostStale;
        IsHostStale = hostStale;
        HostDim = hostDim;
        IsLiveClean = link == SystemLinkState.Live && !hostStale;
        IsLive = link == SystemLinkState.Live;
        IsStale = link == SystemLinkState.Stale;
        IsDisconnected = link == SystemLinkState.Disconnected;

        if (dto is null || link == SystemLinkState.Disconnected)
        {
            ApplyNoData(lastUpdateUtc, nowUtc);
            if (dto is null) return;
        }

        VersionText = string.IsNullOrWhiteSpace(dto.ServerVersion) ? SystemFormat.None : dto.ServerVersion.TrimStart('v', 'V');
        if (link == SystemLinkState.Live)
            UpdatedText = "Updated " + SystemFormat.Age(lastUpdateUtc, nowUtc);
        else if (link == SystemLinkState.Stale)
            UpdatedText = "Stale · last update " + SystemFormat.Age(lastUpdateUtc, nowUtc);

        // ---------- Nodes ----------
        Nodes.Clear();
        DetailDevices.Clear();
        foreach (var d in dto.Devices ?? new List<SystemDeviceDto>())
        {
            var n = new SystemNodeViewModel
            {
                Name = d.Name ?? d.Id ?? SystemFormat.None,
                RoleText = d.Role switch
                {
                    "sensor" => "DHT11 · temp + humidity",
                    "relay" => "Relays · on/off devices",
                    null => "ESP node",
                    _ => "ESP · " + d.Role
                },
                LastSeenText = link == SystemLinkState.Disconnected ? SystemFormat.None : SystemFormat.Age(d.LastSeenUtc, nowUtc),
                WifiText = link == SystemLinkState.Disconnected ? SystemFormat.None : SystemFormat.Dbm(d.WifiSignalDbm),
                WifiWeak = d.WifiSignalDbm is < -75,
            };
            bool? online = link == SystemLinkState.Disconnected ? null : d.Online;
            n.IsOnline = online == true && !dim;
            n.IsOffline = online == false && !dim;
            n.IsLastKnown = dim && online is not null;
            n.IsUnknown = online is null;
            n.StateText = online is null ? "UNKNOWN" : (dim ? "LAST: " : "") + (online == true ? "ONLINE" : "OFFLINE");
            n.DetailText = string.Join(" · ", new[]
            {
                d.FirmwareVersion is null ? null : "fw " + d.FirmwareVersion,
                d.IpAddress,
                d.UptimeSeconds is null ? null : "up " + SystemFormat.Uptime(d.UptimeSeconds)
            }.Where(s => s is not null));
            if (n.DetailText.Length == 0) n.DetailText = SystemFormat.None;
            Nodes.Add(n);
            DetailDevices.Add(n);
        }

        if (link == SystemLinkState.Disconnected) return;

        // ---------- Health status and alert details ----------
        HealthOk = HealthWarning = HealthCritical = HealthUnknown = false;
        var reasons = (dto.HealthReasons ?? new List<string>()).ToList();
        if (dto.ClockSynced == false && !reasons.Any(r => r.Contains("clock", StringComparison.OrdinalIgnoreCase) || r.Contains("NTP", StringComparison.OrdinalIgnoreCase)))
            reasons.Add("Clock not synced (NTP)");
        if (dto.UnderVoltageSinceBoot == true && dto.UnderVoltage != true && !reasons.Any(r => r.Contains("since boot", StringComparison.OrdinalIgnoreCase) || r.Contains("dipped", StringComparison.OrdinalIgnoreCase)))
            reasons.Add("Power dipped since boot");
        if (hostStale && !reasons.Any(r => r.Contains("host metrics", StringComparison.OrdinalIgnoreCase)))
            reasons.Insert(0, "Host metrics unavailable");
        if (reasons.Count == 0 && dto.OverallHealth is "warning" or "critical")
            reasons.Add(dto.OverallHealth == "critical" ? "System reports critical health." : "System reports warning health.");

        if (link == SystemLinkState.Stale)
        {
            HealthUnknown = true;
            HealthWord = "STALE";
            ReasonLine1 = "No update for " + SystemFormat.Age(lastUpdateUtc, nowUtc).Replace(" ago", "") + " (expected every 10 s).";
            ReasonLine2 = "Values below are the last known state.";
        }
        else
        {
            var health = dto.OverallHealth;
            if (hostStale && health == "ok") health = "warning";
            switch (health)
            {
                case "ok": HealthOk = true; HealthWord = "HEALTHY"; break;
                case "warning": HealthWarning = true; HealthWord = "WARNING"; break;
                case "critical": HealthCritical = true; HealthWord = "CRITICAL"; break;
                default: HealthUnknown = true; HealthWord = "UNKNOWN"; break;
            }
            if (reasons.Count == 0)
            {
                int total = dto.Devices?.Count ?? 0;
                int on = dto.Devices?.Count(d => d.Online == true) ?? 0;
                ReasonLine1 = dto.OverallHealth == "ok" ? $"All checks passed · {on} of {total} nodes online" : SystemFormat.None;
                ReasonLine2 = "";
            }
            else if (reasons.Count == 1) { ReasonLine1 = reasons[0]; ReasonLine2 = ""; }
            else
            {
                ReasonLine1 = "• " + reasons[0];
                ReasonLine2 = "• " + reasons[1] + (reasons.Count > 2 ? $"   (+{reasons.Count - 2} more)" : "");
            }
        }

        var conditionCountText = reasons.Count == 1 ? "1 condition" : $"{reasons.Count} conditions";
        AlertCountText = dto.ActiveAlertCount is int alertCount
            ? alertCount > 0 ? $"{alertCount} active" : reasons.Count > 0 ? conditionCountText : "None"
            : reasons.Count > 0 ? conditionCountText : "None";
        AlertDetails = reasons.Count > 0 ? string.Join(" · ", reasons)
            : dto.ActiveAlertCount is > 0 ? "Alert details unavailable."
            : HealthWord is "WARNING" or "CRITICAL" ? ReasonLine1
            : "No active alerts.";

        // ---------- Last reading ----------
        double? readingAge = dto.LastSensorReadingUtc is null ? null : (nowUtc - dto.LastSensorReadingUtc.Value).TotalSeconds;
        var age = SystemFormat.Age(dto.LastSensorReadingUtc, nowUtc);
        LastReadingText = dto.LastSensorReadingUtc is null ? SystemFormat.None : age.Replace(" ago", "");
        LastReadingUnit = dto.LastSensorReadingUtc is null ? "" : "ago";
        LastReadingOk = !dim && readingAge is <= 300;
        LastReadingCritical = !dim && readingAge is > 300;
        LastReadingSub = dto.LastSensorReadingUtc is null ? "No data" : dim ? "At last update" : readingAge > 300 ? "No reading for over 5 min" : "Sensor data fresh";

        string hostAgeText = "Host data " + SystemFormat.Age(dto.HostMetricsCollectedUtc, nowUtc);

        // ---------- CPU temp + power flags ----------
        var f = SystemFormat.ToF(dto.CpuTempC);
        CpuTempText = f is null ? SystemFormat.None : Math.Round(f.Value).ToString(CultureInfo.InvariantCulture);
        CpuTempUnit = f is null ? "" : "°F";
        CpuCritical = !hostDim && (dto.CpuTempC >= 80 || dto.UnderVoltage == true);
        CpuWarning = !hostDim && !CpuCritical && (dto.CpuTempC >= 70 || dto.CpuThrottled == true || (dto.UnderVoltageSinceBoot == true && dto.UnderVoltage != true));
        CpuFlagCritical = CpuCritical;
        CpuHasFlag = false; CpuFlagText = "";
        if (!hostDim)
        {
            if (dto.UnderVoltage == true) { CpuHasFlag = true; CpuFlagText = "LOW VOLT"; }
            else if (dto.CpuThrottled == true) { CpuHasFlag = true; CpuFlagText = "THROTTLED"; }
            else if (dto.CpuTempC >= 70) { CpuHasFlag = true; CpuFlagText = "HOT"; }
            else if (dto.UnderVoltageSinceBoot == true) { CpuHasFlag = true; CpuFlagText = "DIPPED"; }
        }
        CpuSub = hostStale ? hostAgeText : dim ? "At last update"
            : dto.UnderVoltage == true ? ""
            : dto.UnderVoltage == true ? ""
            : dto.CpuThrottled == true ? ""
            : dto.CpuTempC >= 70 ? "Warn ≥ 158 °F"
            : dto.UnderVoltageSinceBoot == true ? "Power dipped"
            : dto.CpuTempC is null ? "No data"
            : "No throttling";

        // ---------- Disk ----------
        DiskReadOnly = dto.FilesystemReadOnly == true;
        DiskText = DiskReadOnly ? "Read-only" : dto.DiskFreeGb is null ? SystemFormat.None : dto.DiskFreeGb.Value.ToString(dto.DiskFreeGb < 10 ? "0.0" : "0.0", CultureInfo.InvariantCulture);
        DiskUnit = DiskReadOnly || dto.DiskFreeGb is null ? "" : "GB";
        DiskCritical = !hostDim && (DiskReadOnly || dto.DiskFreeGb is < 0.5);
        DiskWarning = !hostDim && !DiskCritical && dto.DiskFreeGb is < 2;
        DiskHasFlag = DiskCritical || DiskWarning;
        DiskPillVisible = DiskHasFlag && !DiskReadOnly;
        DiskFlagText = DiskReadOnly ? "CRITICAL" : DiskCritical ? "FULL" : "LOW";
        DiskSub = DiskReadOnly ? "SD read-only · not saving"
            : dto.DiskFreeGb is null ? "No data"
            : hostStale ? hostAgeText
            : dim ? "At last update"
            : dto.DiskFreeGb < 0.5 ? "Under 0.5 GB"
            : dto.DiskFreeGb < 2 ? "Under 2 GB"
            : dto.DiskUsedPercent is null ? "Free space" : $"{dto.DiskUsedPercent.Value:0} % used";
        if (hostDim) { CpuCritical = CpuWarning = DiskCritical = DiskWarning = false; DiskHasFlag = false; DiskPillVisible = false; CpuHasFlag = false; }

        // ---------- Uptime ----------
        var hostUp = dto.HostUptimeSeconds;
        var serverUp = dto.ServerUptimeSeconds;
        ServerUptimeText = SystemFormat.Uptime(hostUp ?? serverUp);
        UptimeSub = hostStale ? hostAgeText
            : dim ? "At last update"
            : hostUp is not null ? $"up {SystemFormat.UptimeShort(hostUp)}"
            : serverUp is null ? "No data"
            : "Uptime";

        // ---------- Visible system metrics ----------
        SumCpuLoad = dto.CpuLoadPercent is null ? SystemFormat.None : $"{dto.CpuLoadPercent.Value:0} %";
        CpuLoadSub = dto.Load1m is double load ? $"1-min load {load:0.00}" : "CPU utilization";
        SumMemory = dto.MemoryUsedPercent is null ? SystemFormat.None : $"{dto.MemoryUsedPercent.Value:0} %";
        MemorySub = dto.MemoryUsedPercent is double usedPercent && dto.MemoryTotalMb is double totalMb
            ? $"{totalMb * usedPercent / 100:0} MB of {totalMb / 1024:0.0} GB"
            : "Memory used";
        SumDatabase = dto.DatabaseSizeMb is null ? SystemFormat.None : $"{dto.DatabaseSizeMb.Value:0} MB";
        var networkParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(dto.WifiSsid)) networkParts.Add($"Wi-Fi {dto.WifiSsid}");
        if (dto.WifiSignalDbm is not null) networkParts.Add(SystemFormat.Dbm(dto.WifiSignalDbm));
        NetworkText = networkParts.Count == 0 ? SystemFormat.None : string.Join(" · ", networkParts);
        NetworkIpText = dto.IpAddresses is { Count: > 0 } ? "IP " + string.Join(", ", dto.IpAddresses) : "IP unavailable";
        var svcs = dto.Services ?? new List<SystemServiceDto>();
        int running = svcs.Count(s => s.Status == "running");
        ServicesSummary = svcs.Count == 0 ? SystemFormat.None : running == svcs.Count ? $"{running} running" : $"{running} of {svcs.Count} running";

        DetailRows.Clear();
        void Row(string label, string value) => DetailRows.Add(new SystemDetailRowViewModel { Label = label, Value = value });
        Row("CPU load", dto.CpuLoadPercent is null && dto.Load1m is null ? SystemFormat.None : $"{SumCpuLoad} · 1-min load {(dto.Load1m is null ? SystemFormat.None : dto.Load1m.Value.ToString("0.00", CultureInfo.InvariantCulture))}");
        Row("Memory", dto.MemoryUsedPercent is null ? SystemFormat.None : $"{dto.MemoryUsedPercent.Value:0} % of {(dto.MemoryTotalMb is null ? SystemFormat.None : (dto.MemoryTotalMb.Value / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB")}");
        Row("Database size", SumDatabase);
        Row("Disk", dto.DiskFreeGb is null ? SystemFormat.None : $"{dto.DiskFreeGb.Value:0.0} GB free" + (dto.DiskUsedPercent is null ? "" : $" · {dto.DiskUsedPercent.Value:0} % used") + (DiskReadOnly ? " · READ-ONLY" : ""));
        Row("Power", dto.UnderVoltage == true ? "Undervoltage now" : dto.UnderVoltageSinceBoot == true ? "Power dipped since boot" : dto.UnderVoltage is null && dto.UnderVoltageSinceBoot is null ? SystemFormat.None : "OK");
        Row("Uptime", SystemFormat.Uptime(hostUp ?? serverUp));
        Row("Server started", FormatServerStarted(dto.ServerStartedUtc));
        Row("Network", NetworkText + " · " + NetworkIpText);
        Row("Clock (NTP)", FormatClockNtp(dto));
        Row("Version", VersionText);
        Row("Active alerts", AlertCountText);
        // Optional fields: shown only when present.
        var opt = new List<string>();
        if (dto.PiModel is not null) opt.Add(dto.PiModel);
        if (dto.OsVersion is not null) opt.Add(dto.OsVersion);
        if (dto.FanRpm is not null) opt.Add($"Fan {dto.FanRpm} rpm");
        if (dto.SupplyVolts is not null) opt.Add("Supply " + dto.SupplyVolts.Value.ToString("0.00", CultureInfo.InvariantCulture) + " V");
        if (dto.ThrottledFlags is not null) opt.Add("Throttle flags " + dto.ThrottledFlags);
        if (dto.HostMetricsCollectedUtc is not null || dto.HostMetricsStale is not null)
            opt.Insert(0, (dto.HostMetricsStale == true ? "Host metrics unavailable · last good " : "Host metrics collected ") + SystemFormat.Age(dto.HostMetricsCollectedUtc, nowUtc));
        DetailFooter = string.Join(" · ", opt);

        Services.Clear();
        foreach (var s in svcs)
        {
            Services.Add(new SystemServiceViewModel
            {
                Name = s.Name ?? SystemFormat.None,
                StatusText = s.Status switch { "running" => "Running", "degraded" => "Degraded", "stopped" => "Stopped", null => SystemFormat.None, _ => s.Status },
                IsRunning = s.Status == "running",
                IsDegraded = s.Status == "degraded",
                IsStopped = s.Status == "stopped",
                DetailText = s.LastError is not null ? "Error: " + s.LastError : "Last run " + SystemFormat.Age(s.LastRunUtc, nowUtc),
            });
        }
    }

    private void ApplyNoData(DateTime? lastUpdateUtc, DateTime nowUtc)
    {
        IsDisconnected = true; IsLive = IsStale = false; IsHostStale = false; HostDim = true;
        UpdatedText = "Disconnected" + (lastUpdateUtc is null ? "" : " · last update " + SystemFormat.Age(lastUpdateUtc, nowUtc));
        HealthOk = HealthWarning = HealthCritical = false; HealthUnknown = true;
        HealthWord = "OFFLINE";
        ReasonLine1 = "No status from the server.";
        ReasonLine2 = "Can't reach the Pi server · retrying" + (lastUpdateUtc is null ? "" : " · last data " + SystemFormat.Age(lastUpdateUtc, nowUtc));
        LastReadingText = CpuTempText = DiskText = ServerUptimeText = SystemFormat.None;
        LastReadingUnit = CpuTempUnit = DiskUnit = "";
        LastReadingSub = CpuSub = DiskSub = UptimeSub = "No data";
        LastReadingOk = LastReadingCritical = CpuWarning = CpuCritical = CpuHasFlag = DiskWarning = DiskCritical = DiskHasFlag = DiskPillVisible = DiskReadOnly = false;
        SumCpuLoad = SumMemory = SumDatabase = ServicesSummary = SystemFormat.None;
        CpuLoadSub = MemorySub = NetworkText = VersionText = AlertCountText = AlertDetails = "No data";
        NetworkIpText = "IP unavailable";
    }
}
