using Microsoft.AspNetCore.SignalR.Client;

namespace Hydroponics.ApiClient.SignalR;

/// <summary>
/// Keeps the live hub retrying. Delays are 0s, 2s, 5s, 10s, then 30s, and the last delay repeats.
/// </summary>
public sealed class LiveHubRetryPolicy : IRetryPolicy
{
    public static readonly TimeSpan MaximumDelay = TimeSpan.FromSeconds(30);

    public TimeSpan? NextRetryDelay(RetryContext retryContext) => DelayForAttempt(retryContext.PreviousRetryCount);

    public static TimeSpan DelayForAttempt(long previousRetryCount)
    {
        var delay = previousRetryCount switch
        {
            <= 0 => TimeSpan.Zero,
            1 => TimeSpan.FromSeconds(2),
            2 => TimeSpan.FromSeconds(5),
            3 => TimeSpan.FromSeconds(10),
            _ => MaximumDelay
        };
        return delay > MaximumDelay ? MaximumDelay : delay;
    }
}
