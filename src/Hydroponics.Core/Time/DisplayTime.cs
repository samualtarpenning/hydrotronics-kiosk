using System.Globalization;

namespace Hydroponics.Core.Time;

/// <summary>IANA zones the kiosk offers, plus display names and UTC conversion.</summary>
public static class DisplayTime
{
    public const string DefaultTimeZoneId = "America/Chicago";

    public static readonly string[] CommonZoneIds =
    [
        "America/Chicago",
        "America/New_York",
        "America/Denver",
        "America/Los_Angeles",
        "America/Phoenix",
        "America/Anchorage",
        "Pacific/Honolulu",
        "UTC"
    ];

    public static TimeZoneInfo? TryFind(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }

    public static bool IsKnownZone(string? id) => TryFind(id) is not null;

    public static string FriendlyName(string? id) => id?.Trim() switch
    {
        "America/Chicago" => "Central Time",
        "America/New_York" => "Eastern Time",
        "America/Denver" => "Mountain Time",
        "America/Los_Angeles" => "Pacific Time",
        "America/Phoenix" => "Arizona",
        "America/Anchorage" => "Alaska",
        "Pacific/Honolulu" => "Hawaii",
        "UTC" or "Etc/UTC" => "UTC",
        null or "" => "Central Time",
        var other => other.Replace('_', ' ')
    };

    public static string FormatOffset(TimeSpan offset)
    {
        var sign = offset < TimeSpan.Zero ? "\u2212" : "+";
        var abs = offset.Duration();
        return abs.Minutes == 0 && abs.Seconds == 0
            ? $"UTC{sign}{abs.Hours}"
            : string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{abs.Hours}:{abs.Minutes:00}");
    }

    public static TimeSpan OffsetAt(string? zoneId, DateTimeOffset utc, int fallbackSeconds)
    {
        var zone = TryFind(zoneId);
        if (zone is not null)
            return zone.GetUtcOffset(utc);
        return Clamp(fallbackSeconds);
    }

    public static DateTimeOffset ToZone(DateTimeOffset utc, string? zoneId, int fallbackSeconds)
    {
        var instant = utc.ToUniversalTime();
        var zone = TryFind(zoneId);
        if (zone is not null)
            return TimeZoneInfo.ConvertTime(instant, zone);
        return instant.ToOffset(Clamp(fallbackSeconds));
    }

    /// <summary>
    /// Converts a wall-clock reading in <paramref name="zoneId"/> to UTC.
    /// An ambiguous fall-back hour uses the standard (earlier) offset.
    /// </summary>
    public static bool TryWallClockToUtc(DateTime wall, string? zoneId, int fallbackSeconds, out DateTimeOffset utc, out string? error)
    {
        wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        var zone = TryFind(zoneId);
        if (zone is null)
        {
            utc = new DateTimeOffset(wall, Clamp(fallbackSeconds)).ToUniversalTime();
            error = null;
            return true;
        }

        if (zone.IsInvalidTime(wall))
        {
            utc = default;
            error = "That time doesn't exist in this time zone.";
            return false;
        }

        if (zone.IsAmbiguousTime(wall))
        {
            var offset = zone.GetAmbiguousTimeOffsets(wall).OrderBy(item => item).First();
            utc = new DateTimeOffset(wall, offset).ToUniversalTime();
            error = null;
            return true;
        }

        utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(wall, zone), TimeSpan.Zero);
        error = null;
        return true;
    }

    public static string ToUtcTimestamp(DateTimeOffset utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> ZonesIncluding(string? current)
    {
        var id = current?.Trim();
        if (string.IsNullOrEmpty(id) || CommonZoneIds.Contains(id, StringComparer.Ordinal))
            return CommonZoneIds;
        var list = new List<string>(CommonZoneIds.Length + 1) { id };
        list.AddRange(CommonZoneIds);
        return list;
    }

    public static bool TryParseUtc(string? text, out DateTimeOffset utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        if (!HasZoneDesignator(trimmed))
        {
            if (!DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var bare))
                return false;
            utc = new DateTimeOffset(DateTime.SpecifyKind(bare, DateTimeKind.Utc));
            return true;
        }

        if (!DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
            return false;
        utc = parsed.ToUniversalTime();
        return true;
    }

    public static bool IsInRange(DateTimeOffset utc) => utc.Year is >= 2020 and <= 2100;

    private static bool HasZoneDesignator(string text)
    {
        if (text.EndsWith('Z') || text.EndsWith('z'))
            return true;
        var time = text.IndexOf('T');
        if (time < 0)
            time = text.IndexOf(' ');
        var from = time < 0 ? 0 : time + 1;
        return text.IndexOf('+', from) >= 0 || text.LastIndexOf('-') > from;
    }

    private static TimeSpan Clamp(int seconds)
    {
        const int max = 14 * 3600;
        if (seconds > max)
            seconds = max;
        if (seconds < -max)
            seconds = -max;
        return TimeSpan.FromSeconds(seconds);
    }
}
