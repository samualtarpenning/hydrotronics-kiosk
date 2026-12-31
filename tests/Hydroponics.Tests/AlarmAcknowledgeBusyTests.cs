using Hydroponics.App.ViewModels;

namespace Hydroponics.Tests;

public class AlarmAcknowledgeBusyTests
{
    [Fact]
    public async Task Acknowledge_ignores_a_second_tap_while_busy()
    {
        var alarms = LoadedAlarms();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        alarms.Acknowledge = async (_, token) =>
        {
            Interlocked.Increment(ref calls);
            started.TrySetResult();
            await release.Task.WaitAsync(token);
        };

        var first = alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(alarms.IsAcknowledgingSelected);
        Assert.False(alarms.CanAcknowledgeSelected);
        Assert.Equal("Acknowledging…", alarms.AcknowledgeSelectedLabel);

        await alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);
        Assert.Equal(1, calls);

        release.TrySetResult();
        await first;

        Assert.False(alarms.IsAcknowledgingSelected);
        Assert.True(alarms.CanAcknowledgeSelected);
        Assert.Equal("Acknowledge", alarms.AcknowledgeSelectedLabel);
        Assert.Equal("", alarms.ErrorText);
    }

    [Fact]
    public async Task Acknowledge_success_clears_the_busy_state()
    {
        var alarms = LoadedAlarms();
        var id = alarms.Selected!.Id;
        alarms.Acknowledge = (_, _) =>
        {
            alarms.SetRows(alarms.Rows.Where(row => row.Id != id));
            return Task.CompletedTask;
        };

        await alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);

        Assert.False(alarms.IsAcknowledgeBusy);
        Assert.DoesNotContain(alarms.Visible, row => row.Id == id);
        Assert.Equal("", alarms.ErrorText);
        Assert.Equal("Acknowledge", alarms.AcknowledgeSelectedLabel);
    }

    [Fact]
    public async Task Acknowledge_failure_restores_the_button_and_shows_the_error()
    {
        var alarms = LoadedAlarms();
        alarms.Acknowledge = (_, _) => throw new HttpRequestException("acknowledge failed");

        await alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);

        Assert.False(alarms.IsAcknowledgingSelected);
        Assert.True(alarms.CanAcknowledgeSelected);
        Assert.Equal("Acknowledge", alarms.AcknowledgeSelectedLabel);
        Assert.Equal("Could not acknowledge the alarm.", alarms.ErrorText);
        Assert.True(alarms.HasError);
        Assert.NotNull(alarms.Selected);
    }

    [Fact]
    public async Task Acknowledge_timeout_restores_the_button_and_shows_the_error()
    {
        var alarms = LoadedAlarms();
        alarms.AcknowledgeTimeout = TimeSpan.FromMilliseconds(40);
        alarms.Acknowledge = (_, token) => Task.Delay(Timeout.Infinite, token);

        await alarms.AcknowledgeSelectedCommand.ExecuteAsync(null);

        Assert.False(alarms.IsAcknowledgingSelected);
        Assert.True(alarms.CanAcknowledgeSelected);
        Assert.Equal("Acknowledge", alarms.AcknowledgeSelectedLabel);
        Assert.Equal("Could not acknowledge the alarm.", alarms.ErrorText);
    }

    [Fact]
    public async Task Acknowledge_all_uses_the_same_busy_guard_failure_and_timeout()
    {
        var alarms = LoadedAlarms();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        alarms.AcknowledgeAllAlarms = async token =>
        {
            Interlocked.Increment(ref calls);
            started.TrySetResult();
            await release.Task.WaitAsync(token);
        };

        var first = alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(alarms.IsAcknowledgingAll);
        Assert.Equal("Acknowledging…", alarms.AcknowledgeAllLabel);
        await alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        Assert.Equal(1, calls);
        release.TrySetResult();
        await first;
        Assert.False(alarms.IsAcknowledgingAll);
        Assert.Equal("Acknowledge all", alarms.AcknowledgeAllLabel);

        alarms.AcknowledgeAllAlarms = _ => throw new HttpRequestException("acknowledge all failed");
        await alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        Assert.Equal("Could not acknowledge the alarms.", alarms.ErrorText);
        Assert.False(alarms.IsAcknowledgeBusy);

        alarms.AcknowledgeTimeout = TimeSpan.FromMilliseconds(40);
        alarms.AcknowledgeAllAlarms = token => Task.Delay(Timeout.Infinite, token);
        await alarms.AcknowledgeAllCommand.ExecuteAsync(null);
        Assert.Equal("Could not acknowledge the alarms.", alarms.ErrorText);
        Assert.False(alarms.IsAcknowledgingAll);
        Assert.Equal("Acknowledge all", alarms.AcknowledgeAllLabel);
    }

    [Fact]
    public void Empty_alarm_list_leaves_the_detail_unselected()
    {
        var alarms = new AlarmsViewModel(new TopBarViewModel());
        alarms.SetRows([]);
        Assert.Null(alarms.Selected);
        Assert.False(alarms.HasSelection);
    }

    private static AlarmsViewModel LoadedAlarms()
    {
        var alarms = new AlarmsViewModel(new TopBarViewModel());
        alarms.SetRows(
        [
            new AlarmRowViewModel { Id = "2", Kind = "crop", Title = "Humidity high", IsWarning = true },
            new AlarmRowViewModel { Id = "1", Kind = "crop", Title = "Humidity critical high", IsCritical = true }
        ]);
        Assert.Equal("2", alarms.Selected?.Id);
        return alarms;
    }
}
