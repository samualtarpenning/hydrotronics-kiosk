namespace Hydroponics.App.Screens;

/// <summary>
/// Throttle for Trends history reloads driven by live readings. Tests pass a shorter value.
/// </summary>
public sealed class ScreenRefreshOptions
{
    public TimeSpan TrendsHistoryThrottle { get; init; } = TimeSpan.FromSeconds(30);
}
