using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeHeadroomProxyManager : IHeadroomProxyManager
{
    public int Port { get; set; } = 8787;

    public string? ErrorToReturn { get; set; }

    public int EnsureRunningCallCount { get; private set; }

    // Runs on each EnsureRunningAsync, e.g. to flip a FakeHeadroomService's proxy to ready.
    public Action? OnEnsureRunning { get; set; }

    public Task<string?> EnsureRunningAsync(CancellationToken cancellationToken = default)
    {
        EnsureRunningCallCount++;
        OnEnsureRunning?.Invoke();
        return Task.FromResult(ErrorToReturn);
    }
}
