using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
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

    /// <summary>Uptime with minutes, matching the System runtime card ("4 d 18 h 41 min").</summary>
    public static string UptimeLong(double? seconds)
    {
        if (seconds is null) return None;
        var t = TimeSpan.FromSeconds(seconds.Value);
        if (t.TotalDays >= 1) return $"{(int)t.TotalDays} d {t.Hours} h {t.Minutes} min";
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

    /// <summary>
    /// Backend semantic version for the UI. Strips <c>+sha</c> build metadata, trims whitespace,
    /// and keeps a single leading <c>v</c>. Null or blank becomes <see cref="None"/>.
    /// </summary>
    public static string ServerVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return None;

        var text = version.Trim();
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
            text = text[..plus].Trim();
        if (text.Length == 0)
            return None;

        text = text.TrimStart('v', 'V');
        return text.Length == 0 ? None : "v" + text;
    }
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
    [ObservableProperty] private bool _isServerStatus;
    [ObservableProperty] private bool _isServerOnline;
    public bool IsSystemTime { get; init; }
    public ICommand? ActionCommand { get; init; }
}

public partial class SystemTileViewModel : ObservableObject
{
    [ObservableProperty] private string _title = "";
    private bool _isAlertHistory;
    private bool _hasAlertHistory;
    public bool IsAlertHistory
    {
        get => _isAlertHistory;
        set
        {
            if (SetProperty(ref _isAlertHistory, value))
                OnPropertyChanged(nameof(ShowNoAlertHistory));
        }
    }
    public bool HasAlertHistory
    {
        get => _hasAlertHistory;
        set
        {
            if (SetProperty(ref _hasAlertHistory, value))
                OnPropertyChanged(nameof(ShowNoAlertHistory));
        }
    }
    public ObservableCollection<SystemDetailRowViewModel> Rows { get; } = new();
    public ObservableCollection<AlarmRowViewModel> AlertHistory { get; } = new();
    public bool ShowNoAlertHistory => IsAlertHistory && !HasAlertHistory;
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
    public ObservableCollection<SystemTileViewModel> SystemTiles { get; } = new();
    public ObservableCollection<AlarmRowViewModel> RecentAlertHistory { get; } = new();
    public ObservableCollection<SystemDetailRowViewModel> DetailRowsRight { get; } = new();
    public ObservableCollection<SystemNodeViewModel> DetailDevices { get; } = new();
    public ObservableCollection<SystemServiceViewModel> Services { get; } = new();
    [ObservableProperty] private string _servicesSummary = SystemFormat.None;
    /// <summary>Optional host facts (model, OS, fan, supply voltage, throttle flags), only those present.</summary>
    [ObservableProperty] private string _detailFooter = "";
    private string _cameraDiagnostic = "Camera idle";

    // Collapsed Details summary line
    [ObservableProperty] private string _sumCpuLoad = SystemFormat.None;
    [ObservableProperty] private string _sumMemory = SystemFormat.None;
    [ObservableProperty] private string _sumDatabase = SystemFormat.None;
    [ObservableProperty] private string _cpuLoadSub = "";
    [ObservableProperty] private string _memorySub = "";
    [ObservableProperty] private string _networkText = SystemFormat.None;
    [ObservableProperty] private string _networkIpText = "IP unavailable";
    [ObservableProperty] private string _versionText = SystemFormat.None;
    /// <summary>Kiosk release version, distinct from the server version on the runtime card.</summary>
    public string KioskVersionText { get; } = Hydroponics.App.KioskVersion.Current;
    [ObservableProperty] private string _alertCountText = "No data";
    [ObservableProperty] private string _alertDetails = "No data";

    [ObservableProperty] private string _clockText = "9:27 PM";
    [ObservableProperty] private int _activeAlarmCount = 2;
    [ObservableProperty] private bool _hasActiveAlarms = true;

    public INavigationService? Navigation { get; set; }

    [RelayCommand] private void NavigateHome() => Navigation?.Navigate(NavigationKeys.Home);
    [RelayCommand] private void NavigateTrends() => Navigation?.Navigate(NavigationKeys.Trends);
    [RelayCommand] private void NavigateControls() => Navigation?.Navigate(NavigationKeys.Controls);
    [RelayCommand] private void NavigateVideo() => Navigation?.Navigate(NavigationKeys.Video);
    [RelayCommand] private void NavigateAlarms() => Navigation?.Navigate(NavigationKeys.Alarms);

    /// <summary>
    /// Header status dot. A healthy HTTP payload does not turn this green; only SignalR <see cref="LiveConnectionState.Connected"/> does.
    /// </summary>
    public void ApplyLiveConnection(LiveConnectionState state)
    {
        IsSignalConnected = state == LiveConnectionState.Connected;
        IsSignalBusy = state is LiveConnectionState.Connecting or LiveConnectionState.Reconnecting;
        IsSignalOffline = state == LiveConnectionState.Disconnected;

        var online = SystemTiles.SelectMany(tile => tile.Rows).FirstOrDefault(row => row.IsServerStatus);
        if (online is not null)
            online.IsServerOnline = IsSignalConnected && online.Value == "Online";
        RefreshLayout();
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

        ApplyServerVersion(dto.ServerVersion);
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
                    "sensor" => "Sensor board",
                    "relay" => "Garden Relays",
                    null => "Device",
                    _ => d.Role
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

        if (link == SystemLinkState.Disconnected)
        {
            RememberStatus(dto, link, nowUtc);
            return;
        }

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
        string Flag(bool? value) => value is bool flag ? flag ? "Yes" : "No" : SystemFormat.None;
        string Utc(DateTime? value) => value?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        Row("System health", HealthWord);
        Row("Health reasons", reasons.Count == 0 ? "None" : string.Join(" · ", reasons));
        Row("Status update", UpdatedText);
        Row("Network version", VersionText);
        Row("Server started", FormatServerStarted(dto.ServerStartedUtc));
        Row("Server uptime", SystemFormat.Uptime(serverUp));
        Row("Hostname", dto.Hostname ?? SystemFormat.None);
        Row("Host uptime", SystemFormat.Uptime(hostUp));
        Row("IP addresses", dto.IpAddresses is { Count: > 0 } ? string.Join(", ", dto.IpAddresses) : SystemFormat.None);
        Row("Wi-Fi network", dto.WifiSsid ?? SystemFormat.None);
        Row("Wi-Fi signal", SystemFormat.Dbm(dto.WifiSignalDbm));
        Row("CPU temperature", SystemFormat.ToF(dto.CpuTempC) is double cpuF ? $"{cpuF:0.0} °F" : SystemFormat.None);
        Row("CPU throttled", Flag(dto.CpuThrottled));
        Row("Undervoltage now", Flag(dto.UnderVoltage));
        Row("Undervoltage since boot", Flag(dto.UnderVoltageSinceBoot));
        Row("CPU load", dto.CpuLoadPercent is double cpuLoad ? $"{cpuLoad:0.0} %" : SystemFormat.None);
        Row("1-minute load", dto.Load1m is double load1m ? load1m.ToString("0.00", CultureInfo.InvariantCulture) : SystemFormat.None);
        Row("Memory used", dto.MemoryUsedPercent is double memoryPercent ? $"{memoryPercent:0.0} %" : SystemFormat.None);
        Row("Memory total", dto.MemoryTotalMb is double memoryTotal ? $"{memoryTotal:0} MB ({memoryTotal / 1024:0.0} GB)" : SystemFormat.None);
        Row("Disk free", dto.DiskFreeGb is double diskFree ? $"{diskFree:0.0} GB" : SystemFormat.None);
        Row("Disk used", dto.DiskUsedPercent is double diskUsed ? $"{diskUsed:0.0} %" : SystemFormat.None);
        Row("Filesystem read-only", Flag(dto.FilesystemReadOnly));
        Row("Host metrics collected", dto.HostMetricsCollectedUtc is null ? SystemFormat.None : $"{Utc(dto.HostMetricsCollectedUtc)} · {SystemFormat.Age(dto.HostMetricsCollectedUtc, nowUtc)}");
        Row("Host metrics stale", Flag(dto.HostMetricsStale));
        Row("Device model", dto.PiModel ?? SystemFormat.None);
        Row("Operating system", dto.OsVersion ?? SystemFormat.None);
        Row("Fan speed", dto.FanRpm is int fanRpm ? $"{fanRpm} rpm" : SystemFormat.None);
        Row("Supply voltage", dto.SupplyVolts is double supply ? $"{supply:0.00} V" : SystemFormat.None);
        Row("Throttle flags", dto.ThrottledFlags ?? SystemFormat.None);
        Row("Database size", SumDatabase);
        Row("Clock synchronized", Flag(dto.ClockSynced));
        Row("Clock (NTP)", FormatClockNtp(dto));
        Row("Time settings", dto.Time is null
            ? SystemFormat.None
            : $"UTC {dto.Time.ServerUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} · {dto.Time.TimeZoneId} · offset {TimeSpan.FromSeconds(dto.Time.UtcOffsetSeconds):hh\\:mm} · NTP {Flag(dto.Time.NtpEnabled)} · synced {Flag(dto.Time.NtpSynced)} · {dto.Time.TimeSource}");
        Row("Last sensor reading", dto.LastSensorReadingUtc is null ? SystemFormat.None : $"{SystemFormat.Age(dto.LastSensorReadingUtc, nowUtc)} · {Utc(dto.LastSensorReadingUtc)}");
        Row("Active alerts", dto.ActiveAlertCount?.ToString(CultureInfo.InvariantCulture) ?? SystemFormat.None);
        foreach (var device in dto.Devices ?? [])
        {
            var name = device.Name ?? device.Id ?? "Device";
            Row($"Device · {name}", $"ID {device.Id ?? SystemFormat.None} · role {device.Role ?? SystemFormat.None} · online {Flag(device.Online)} · last seen {Utc(device.LastSeenUtc)} · Wi-Fi {SystemFormat.Dbm(device.WifiSignalDbm)} · uptime {SystemFormat.Uptime(device.UptimeSeconds)} · firmware {device.FirmwareVersion ?? SystemFormat.None} · IP {device.IpAddress ?? SystemFormat.None}");
        }
        foreach (var service in svcs)
        {
            var serviceStatus = service.Status switch { "running" => "Running", "degraded" => "Degraded", "stopped" => "Stopped", null => SystemFormat.None, _ => service.Status };
            Row($"Service · {service.Name ?? SystemFormat.None}", $"Status {serviceStatus} · last run {SystemFormat.Age(service.LastRunUtc, nowUtc)} · error {service.LastError ?? "None"}");
        }

        var sensorAge = dto.LastSensorReadingUtc is null ? SystemFormat.None : SystemFormat.Age(dto.LastSensorReadingUtc, nowUtc);
        var cpuTempDisplay = SystemFormat.ToF(dto.CpuTempC) is double tempF ? $"{tempF:0.0} °F" : SystemFormat.None;
        var load1mDisplay = dto.Load1m?.ToString("0.00", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        var memoryTotalDisplay = dto.MemoryTotalMb?.ToString("0", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        var diskFreeDisplay = dto.DiskFreeGb?.ToString("0.0", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        var diskUsedDisplay = dto.DiskUsedPercent?.ToString("0.0", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        var fanDisplay = dto.FanRpm?.ToString(CultureInfo.InvariantCulture) ?? SystemFormat.None;
        var supplyDisplay = dto.SupplyVolts?.ToString("0.00", CultureInfo.InvariantCulture) ?? SystemFormat.None;
        SystemTiles.Clear();
        SystemTileViewModel Tile(string title, params (string Label, string Value)[] rows)
        {
            var tile = new SystemTileViewModel { Title = title };
            foreach (var (label, value) in rows)
                tile.Rows.Add(new SystemDetailRowViewModel { Label = label, Value = value });
            SystemTiles.Add(tile);
            return tile;
        }

        Tile("SYSTEM:",
            ("Status", HealthWord),
            ("Updated", UpdatedText),
            ("Details", reasons.Count == 0 ? "No health warnings" : string.Join(" · ", reasons)),
            ("Last reading", sensorAge),
            ("Alerts", AlertCountText),
            ("Version", VersionText));
        Tile("CPU:",
            ("Temperature", cpuTempDisplay),
            ("Load", SumCpuLoad),
            ("1-minute", load1mDisplay),
            ("Undervoltage", $"Now {Flag(dto.UnderVoltage)} · since boot {Flag(dto.UnderVoltageSinceBoot)}"));
        Tile("MEMORY:",
            ("Used", SumMemory),
            ("Capacity", memoryTotalDisplay + " MB"),
            ("In use", MemorySub));
        Tile("DISK:",
            ("Free", diskFreeDisplay + " GB"),
            ("Used", diskUsedDisplay + "%"),
            ("Read-only", Flag(dto.FilesystemReadOnly)),
            ("Database", SumDatabase));
        var alertHistoryTile = Tile("ALERT HISTORY:");
        alertHistoryTile.IsAlertHistory = true;
        foreach (var alert in RecentAlertHistory)
            alertHistoryTile.AlertHistory.Add(alert);
        alertHistoryTile.HasAlertHistory = alertHistoryTile.AlertHistory.Count > 0;
        var networkTile = Tile("NETWORK / SERVER:",
            ("Addresses", dto.IpAddresses is { Count: > 0 } ? string.Join(", ", dto.IpAddresses) : SystemFormat.None),
            ("Wi-Fi", dto.WifiSsid ?? SystemFormat.None),
            ("Signal", SystemFormat.Dbm(dto.WifiSignalDbm)));
        networkTile.Rows.Add(new SystemDetailRowViewModel
        {
            Label = "System time",
            Value = SystemTimeSummary,
            IsSystemTime = true,
            ActionCommand = OpenTimeEditorCommand
        });
        networkTile.Rows.Add(new SystemDetailRowViewModel
        {
            Label = "Online",
            Value = link == SystemLinkState.Live ? "Online" : link == SystemLinkState.Stale ? "Stale" : "Offline",
            IsServerStatus = true,
            IsServerOnline = link == SystemLinkState.Live
        });
        networkTile.Rows.Add(new SystemDetailRowViewModel { Label = "Server uptime", Value = SystemFormat.Uptime(serverUp) });
        networkTile.Rows.Add(new SystemDetailRowViewModel { Label = "Started", Value = FormatServerStarted(dto.ServerStartedUtc) });
        networkTile.Rows.Add(new SystemDetailRowViewModel { Label = "Camera", Value = _cameraDiagnostic });
        DetailFooter = "";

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

        RememberStatus(dto, link, nowUtc);
    }

    /// <summary>
    /// Shows <paramref name="version"/> on the System tile and in the detail rows.
    /// Blank values are ignored so a dashboard seed stays up until a payload carries a version.
    /// </summary>
    public void ApplyServerVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return;

        var formatted = SystemFormat.ServerVersion(version);
        if (formatted == SystemFormat.None)
            return;

        VersionText = formatted;
        var detail = DetailRows.FirstOrDefault(row => row.Label == "Network version");
        if (detail is not null)
            detail.Value = formatted;
        var systemTile = SystemTiles.FirstOrDefault(tile => tile.Title == "SYSTEM:");
        var versionRow = systemTile?.Rows.FirstOrDefault(row => row.Label == "Version");
        if (versionRow is not null)
            versionRow.Value = formatted;
        RefreshLayout();
    }

    public void ApplyCameraDiagnostic(string? diagnostic)
    {
        _cameraDiagnostic = string.IsNullOrWhiteSpace(diagnostic) ? SystemFormat.None : diagnostic.Trim();
        var networkTile = SystemTiles.FirstOrDefault(tile => tile.Title == "NETWORK / SERVER:");
        var row = networkTile?.Rows.FirstOrDefault(item => item.Label == "Camera");
        if (row is not null)
            row.Value = _cameraDiagnostic;
        RefreshLayout();
    }

    public void SetRecentAlertHistory(IEnumerable<AlarmRowViewModel> alerts)
    {
        RecentAlertHistory.Clear();
        foreach (var alert in alerts.Take(10))
            RecentAlertHistory.Add(alert);

        var historyTile = SystemTiles.FirstOrDefault(tile => tile.IsAlertHistory);
        if (historyTile is null)
            return;

        historyTile.AlertHistory.Clear();
        foreach (var alert in RecentAlertHistory)
            historyTile.AlertHistory.Add(alert);
        historyTile.HasAlertHistory = historyTile.AlertHistory.Count > 0;
    }

    private void ApplyNoData(DateTime? lastUpdateUtc, DateTime nowUtc)
    {
        IsDisconnected = true; IsLive = IsStale = false; IsHostStale = false; HostDim = true;
        UpdatedText = "Disconnected" + (lastUpdateUtc is null ? "" : " · last update " + SystemFormat.Age(lastUpdateUtc, nowUtc));
        HealthOk = HealthWarning = HealthCritical = false; HealthUnknown = true;
        HealthWord = "OFFLINE";
        ReasonLine1 = "No status from the server.";
        ReasonLine2 = "Can't reach the server · retrying" + (lastUpdateUtc is null ? "" : " · last data " + SystemFormat.Age(lastUpdateUtc, nowUtc));
        LastReadingText = CpuTempText = DiskText = ServerUptimeText = SystemFormat.None;
        LastReadingUnit = CpuTempUnit = DiskUnit = "";
        LastReadingSub = CpuSub = DiskSub = UptimeSub = "No data";
        LastReadingOk = LastReadingCritical = CpuWarning = CpuCritical = CpuHasFlag = DiskWarning = DiskCritical = DiskHasFlag = DiskPillVisible = DiskReadOnly = false;
        SumCpuLoad = SumMemory = SumDatabase = ServicesSummary = SystemFormat.None;
        CpuLoadSub = MemorySub = NetworkText = VersionText = AlertCountText = AlertDetails = "No data";
        NetworkIpText = "IP unavailable";
        SystemTiles.Clear();
        RememberStatus(null, SystemLinkState.Disconnected, nowUtc);
    }
}
