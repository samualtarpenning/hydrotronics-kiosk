using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;

namespace Hydroponics.Core.Time;

public sealed class ServerClock : IServerClock
{
    private readonly object _gate = new();
    private DateTimeOffset _syncedUtc;
    private long _syncedTick;
    private bool _isSynced;
    private string _timeZoneId;
    private int _utcOffsetSeconds;
    private bool _ntpEnabled = true;
    private bool _ntpSynced;
    private string _timeSource = "ntp";
    private TimeZoneInfo? _zone;

    public ServerClock()
    {
        _timeZoneId = DisplayTime.DefaultTimeZoneId;
        _zone = DisplayTime.TryFind(_timeZoneId);
        _utcOffsetSeconds = _zone is null
            ? -21600
            : (int)_zone.GetUtcOffset(DateTimeOffset.UtcNow).TotalSeconds;
    }

    public DateTimeOffset UtcNow
    {
        get
        {
            lock (_gate)
            {
                if (!_isSynced)
                    return DateTimeOffset.Now;
                var elapsed = Environment.TickCount64 - _syncedTick;
                return _syncedUtc + TimeSpan.FromMilliseconds(elapsed);
            }
        }
    }

    public DateTimeOffset DisplayNow
    {
        get
        {
            lock (_gate)
            {
                if (!_isSynced)
                    return DateTimeOffset.Now;
            }

            return ToDisplay(UtcNow);
        }
    }

    public string TimeZoneId
    {
        get { lock (_gate) return _timeZoneId; }
    }

    public int UtcOffsetSeconds
    {
        get { lock (_gate) return _utcOffsetSeconds; }
    }

    public bool NtpEnabled
    {
        get { lock (_gate) return _ntpEnabled; }
    }

    public bool NtpSynced
    {
        get { lock (_gate) return _ntpSynced; }
    }

    public string TimeSource
    {
        get { lock (_gate) return _timeSource; }
    }

    public bool IsSynced
    {
        get { lock (_gate) return _isSynced; }
    }

    public event EventHandler? Changed;

    public DateTimeOffset ToDisplay(DateTimeOffset utc)
    {
        TimeZoneInfo? zone;
        int fallback;
        lock (_gate)
        {
            zone = _zone;
            fallback = _utcOffsetSeconds;
        }

        var instant = utc.ToUniversalTime();
        if (zone is not null)
            return TimeZoneInfo.ConvertTime(instant, zone);
        return instant.ToOffset(DisplayTime.OffsetAt(null, instant, fallback));
    }

    public DateTimeOffset ToDisplay(DateTime utc)
    {
        var specified = utc.Kind switch
        {
            DateTimeKind.Local => utc.ToUniversalTime(),
            DateTimeKind.Utc => utc,
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };
        return ToDisplay(new DateTimeOffset(specified, TimeSpan.Zero));
    }

    public void Sync(SystemTimeDto time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var utc = time.ServerUtc.ToUniversalTime();
        var zoneId = string.IsNullOrWhiteSpace(time.TimeZoneId)
            ? DisplayTime.DefaultTimeZoneId
            : time.TimeZoneId.Trim();
        var zone = DisplayTime.TryFind(zoneId);
        var source = string.IsNullOrWhiteSpace(time.TimeSource)
            ? time.NtpEnabled ? "ntp" : "manual"
            : time.TimeSource.Trim().ToLowerInvariant();
        lock (_gate)
        {
            _syncedUtc = utc;
            _syncedTick = Environment.TickCount64;
            _isSynced = true;
            _timeZoneId = zoneId;
            _zone = zone;
            _utcOffsetSeconds = zone is not null
                ? (int)zone.GetUtcOffset(utc).TotalSeconds
                : time.UtcOffsetSeconds;
            _ntpEnabled = time.NtpEnabled;
            _ntpSynced = time.NtpSynced;
            _timeSource = source is "manual" or "ntp" ? source : time.NtpEnabled ? "ntp" : "manual";
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SyncFromGeneratedAt(DateTimeOffset generatedAt)
    {
        var utc = generatedAt.ToUniversalTime();
        lock (_gate)
        {
            _syncedUtc = utc;
            _syncedTick = Environment.TickCount64;
            _isSynced = true;
            _zone ??= DisplayTime.TryFind(_timeZoneId);
            if (_zone is not null)
                _utcOffsetSeconds = (int)_zone.GetUtcOffset(utc).TotalSeconds;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Sync(DashboardResponse dashboard)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        if (dashboard.Time is not null)
            Sync(dashboard.Time);
        else if (dashboard.GeneratedAt != default)
            SyncFromGeneratedAt(dashboard.GeneratedAt);
    }

    public void Sync(SystemStatusDto status)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (status.Time is not null)
            Sync(status.Time);
    }
}
