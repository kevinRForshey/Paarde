using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// The status bar's spinner: what the app is busy with in the background.
public class BackgroundActivityTests
{
    private readonly FakeUiDispatcher _dispatcher = new();

    [Fact]
    public void Begin_ShowsTheTaskUntilItIsDisposed()
    {
        var sut = new BackgroundActivity(_dispatcher);

        var token = sut.Begin("Running git…");
        _dispatcher.RunPending();
        Assert.True(sut.IsBusy);
        Assert.Equal("Running git…", sut.Description);

        token.Dispose();
        _dispatcher.RunPending();
        Assert.False(sut.IsBusy);
        Assert.Equal(string.Empty, sut.Description);
    }

    [Fact]
    public void OverlappingTasks_ShowTheNewest_AndCountTheRest()
    {
        var sut = new BackgroundActivity(_dispatcher);

        var first = sut.Begin("Running checks…");
        var second = sut.Begin("Claude is thinking…");
        _dispatcher.RunPending();
        Assert.Equal("Claude is thinking…", sut.Description);
        Assert.Equal("+1 more", sut.MoreText);

        second.Dispose();
        _dispatcher.RunPending();
        Assert.Equal("Running checks…", sut.Description);
        Assert.Equal(string.Empty, sut.MoreText);
        Assert.True(sut.IsBusy);

        first.Dispose();
        first.Dispose();
        _dispatcher.RunPending();
        Assert.False(sut.IsBusy);
        Assert.Equal(0, sut.Count);
    }

    [Fact]
    public void Follow_BeginsWhenTheFlagTurnsOn_AndEndsWhenItTurnsOff()
    {
        var sut = new BackgroundActivity(_dispatcher);

        var token = sut.Follow(null, busy: true, "Running checks…");
        token = sut.Follow(token, busy: true, "Running checks…");
        _dispatcher.RunPending();
        Assert.Equal(1, sut.Count);

        token = sut.Follow(token, busy: false, "Running checks…");
        _dispatcher.RunPending();
        Assert.Null(token);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task ActivityTrackingRunner_ShowsThinking_UntilTheRunEnds_EvenWhenCancelled()
    {
        var activity = new BackgroundActivity(_dispatcher);
        var inner = new FakeLlmRunner { CompleteImmediately = false };
        var sut = new ActivityTrackingRunner(inner, activity);

        using var cancel = new CancellationTokenSource();
        var run = sut.RunPromptAsync("prompt", cancellationToken: cancel.Token);
        _dispatcher.RunPending();
        Assert.True(activity.IsBusy);
        Assert.Equal(ActivityTrackingRunner.ThinkingText, activity.Description);

        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        _dispatcher.RunPending();
        Assert.False(activity.IsBusy);
    }
}
