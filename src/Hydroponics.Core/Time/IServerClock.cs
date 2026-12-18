using Hydroponics.Core.Contract;
using Hydroponics.Core.Devices;

namespace Hydroponics.Core.Time;

/// <summary>
/// Server time for the kiosk. After a sync, <see cref="UtcNow"/> advances from the server
/// timestamp with <see cref="Environment.TickCount64"/>, so a jump in the Pi's local clock
/// does not move the displayed time. Nothing here polls HTTP.
/// </summary>
public interface IServerClock
{
    /// <summary>
    /// Server UTC after sync (offset zero). Before the first sync this is <see cref="DateTimeOffset.Now"/>.
    /// </summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>
    /// Current time in the server time zone. Before the first sync this is <see cref="DateTimeOffset.Now"/>.
    /// </summary>
    DateTimeOffset DisplayNow { get; }

    string TimeZoneId { get; }

    int UtcOffsetSeconds { get; }

    bool NtpEnabled { get; }

    bool NtpSynced { get; }

    /// <summary><c>ntp</c> or <c>manual</c>.</summary>
    string TimeSource { get; }

    bool IsSynced { get; }

    event EventHandler? Changed;

    DateTimeOffset ToDisplay(DateTimeOffset utc);

    DateTimeOffset ToDisplay(DateTime utc);

    void Sync(SystemTimeDto time);

    /// <summary>
    /// Keeps the current zone and NTP flags and re-anchors UTC to <paramref name="generatedAt"/>.
    /// Used when a pre-v1.1.0 dashboard has <c>generatedAt</c> and no <c>time</c> object.
    /// </summary>
    void SyncFromGeneratedAt(DateTimeOffset generatedAt);

    void Sync(DashboardResponse dashboard);

    /// <summary>Syncs when <see cref="SystemStatusDto.Time"/> is present. A missing time leaves the clock alone.</summary>
    void Sync(SystemStatusDto status);
}
