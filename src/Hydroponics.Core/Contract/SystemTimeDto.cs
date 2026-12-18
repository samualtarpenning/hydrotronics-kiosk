using System.Text.Json.Serialization;

namespace Hydroponics.Core.Contract;

/// <summary>
/// Server clock from <c>GET /api/system/time</c>, and the optional <c>time</c> object on
/// dashboard and system status. JSON is camelCase. <c>timeSource</c> is <c>ntp</c> or <c>manual</c>.
/// </summary>
public sealed class SystemTimeDto
{
    public DateTimeOffset ServerUtc { get; set; }

    public string TimeZoneId { get; set; } = "America/Chicago";

    public int UtcOffsetSeconds { get; set; }

    public bool NtpEnabled { get; set; }

    public bool NtpSynced { get; set; }

    /// <summary><c>ntp</c> or <c>manual</c>.</summary>
    public string TimeSource { get; set; } = "ntp";
}

/// <summary>
/// Body of <c>PUT /api/system/time</c>. Omitted properties are left unchanged.
/// <see cref="UtcTime"/> is an ISO-8601 UTC timestamp and is required when NTP is turned off.
/// </summary>
public sealed class UpdateSystemTimeRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UseNtp { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UtcTime { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TimeZoneId { get; set; }
}
