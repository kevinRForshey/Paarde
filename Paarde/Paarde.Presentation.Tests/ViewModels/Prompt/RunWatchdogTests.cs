using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public class RunWatchdogTests
{
    [Fact]
    public async Task NoProgress_StopsTheRunAsIdle()
    {
        using var watchdog = new RunWatchdog(TimeSpan.FromMilliseconds(50), CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(Timeout.Infinite, watchdog.Token));

        Assert.True(watchdog.WentIdle);
        Assert.False(watchdog.HitCap);
        Assert.True(watchdog.TimedOut);
    }

    [Fact]
    public async Task Progress_RestartsTheIdleLimit()
    {
        using var watchdog = new RunWatchdog(TimeSpan.FromMilliseconds(300), CancellationToken.None);

        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(150);
            watchdog.Progress();
        }

        Assert.False(watchdog.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task SteadyProgress_StillStopsAtTheHardCap()
    {
        using var watchdog = new RunWatchdog(TimeSpan.FromMilliseconds(250), CancellationToken.None);

        while (!watchdog.Token.IsCancellationRequested)
        {
            await Task.Delay(10);
            watchdog.Progress();
        }

        Assert.True(watchdog.HitCap);
        Assert.False(watchdog.WentIdle);
    }

    [Fact]
    public void UserCancel_IsNotATimeout()
    {
        using var user = new CancellationTokenSource();
        using var watchdog = new RunWatchdog(TimeSpan.FromMinutes(5), user.Token);

        user.Cancel();

        Assert.True(watchdog.Token.IsCancellationRequested);
        Assert.False(watchdog.TimedOut);
    }

    [Fact]
    public void ProgressAfterDispose_DoesNotThrow()
    {
        var watchdog = new RunWatchdog(TimeSpan.FromMinutes(5), CancellationToken.None);
        watchdog.Dispose();

        watchdog.Progress();
    }
}
