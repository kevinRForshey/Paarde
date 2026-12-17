using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public class RunWatchdogTests
{
    [Fact]
    public async Task NoProgress_StopsTheRunAsIdle()
    {
        // The hard cap is 6x the idle limit. At 50 ms a starved CI runner fired the 300 ms cap timer
        // before the idle one, so the idle limit is 200 ms: the cap then trails it by a full second.
        using var watchdog = new RunWatchdog(TimeSpan.FromMilliseconds(200), CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(Timeout.Infinite, watchdog.Token));

        Assert.True(watchdog.WentIdle);
        Assert.False(watchdog.HitCap);
        Assert.True(watchdog.TimedOut);
    }

    [Fact]
    public async Task Progress_RestartsTheIdleLimit()
    {
        // Wide margins: a busy CI runner can oversleep a short Task.Delay. Four 250 ms gaps add up
        // past the 1 s idle limit, so only the restarts keep it alive; one gap would have to
        // oversleep by 750 ms to fail it.
        using var watchdog = new RunWatchdog(TimeSpan.FromSeconds(1), CancellationToken.None);

        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(250);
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
