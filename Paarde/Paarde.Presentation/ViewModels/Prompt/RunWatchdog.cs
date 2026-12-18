namespace Paarde.Presentation.ViewModels.Prompt;

// Decides when a prompt run has taken too long. The limit is an idle limit: it starts again
// every time the agent streams text or finishes a tool call (Progress), so a long run that is
// still working isn't killed just for being long - a spec design that reads the codebase and then
// writes a big document easily passes a fixed 300s. A hard cap of MaxRunMultiplier × the idle
// limit still stops a run that keeps trickling output forever.
internal sealed class RunWatchdog : IDisposable
{
    internal const int MaxRunMultiplier = 6;

    private readonly TimeSpan _idleLimit;
    private readonly CancellationTokenSource _idle;
    private readonly CancellationTokenSource _cap;
    private readonly CancellationTokenSource _linked;
    private volatile bool _disposed;

    // timeProvider is for tests: a fake clock makes the idle and cap timers deterministic, where
    // real timers made RunWatchdogTests flaky on slow CI runners.
    public RunWatchdog(TimeSpan idleLimit, CancellationToken userToken, TimeProvider? timeProvider = null)
    {
        timeProvider ??= TimeProvider.System;
        _idleLimit = idleLimit;
        _idle = new CancellationTokenSource(idleLimit, timeProvider);
        _cap = new CancellationTokenSource(idleLimit * MaxRunMultiplier, timeProvider);
        _linked = CancellationTokenSource.CreateLinkedTokenSource(userToken, _idle.Token, _cap.Token);
    }

    // Cancelled by the user's token, the idle limit or the hard cap.
    public CancellationToken Token => _linked.Token;

    public bool WentIdle => _idle.IsCancellationRequested;

    public bool HitCap => _cap.IsCancellationRequested && !_idle.IsCancellationRequested;

    public bool TimedOut => WentIdle || HitCap;

    // Called from the runner's background thread; may race with Dispose at the end of a run.
    public void Progress()
    {
        if (_disposed || _idle.IsCancellationRequested)
        {
            return;
        }

        try
        {
            _idle.CancelAfter(_idleLimit);
        }
        catch (ObjectDisposedException)
        {
            // The run finished between the check above and the reset: nothing left to watch.
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _linked.Dispose();
        _idle.Dispose();
        _cap.Dispose();
    }
}
