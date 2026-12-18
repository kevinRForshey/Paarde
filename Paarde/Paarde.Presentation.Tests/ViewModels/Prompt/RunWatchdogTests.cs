using Microsoft.Extensions.Time.Testing;
using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public class RunWatchdogTests
{
    // The timing cases run on a FakeTimeProvider: with real timers a starved CI runner could
    // oversleep a Task.Delay or fire the cap before the idle limit, so no margin was ever safe.
    private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(10);

    [Fact]
    public void NoProgress_StopsTheRunAsIdle()
    {
        var time = new FakeTimeProvider();
        using var watchdog = new RunWatchdog(IdleLimit, CancellationToken.None, time);

        time.Advance(IdleLimit - TimeSpan.FromMilliseconds(1));
        Assert.False(watchdog.Token.IsCancellationRequested);

        time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.True(watchdog.Token.IsCancellationRequested);
        Assert.True(watchdog.WentIdle);
        Assert.False(watchdog.HitCap);
        Assert.True(watchdog.TimedOut);
    }

    [Fact]
    public void Progress_RestartsTheIdleLimit()
    {
        var time = new FakeTimeProvider();
        using var watchdog = new RunWatchdog(IdleLimit, CancellationToken.None, time);

        // Five gaps of 80% of the limit add up to four limits: only the restarts keep it alive.
        for (var i = 0; i < 5; i++)
        {
            time.Advance(IdleLimit * 0.8);
            watchdog.Progress();
        }

        Assert.False(watchdog.Token.IsCancellationRequested);
        Assert.False(watchdog.TimedOut);
    }

    [Fact]
    public void SteadyProgress_StillStopsAtTheHardCap()
    {
        var time = new FakeTimeProvider();
        using var watchdog = new RunWatchdog(IdleLimit, CancellationToken.None, time);
        var cap = IdleLimit * RunWatchdog.MaxRunMultiplier;
        var step = IdleLimit / 2;

        for (var elapsed = TimeSpan.Zero; elapsed < cap - step; elapsed += step)
        {
            time.Advance(step);
            watchdog.Progress();
            Assert.False(watchdog.Token.IsCancellationRequested);
        }

        time.Advance(step);

        Assert.True(watchdog.Token.IsCancellationRequested);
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
