namespace Paarde.Presentation.Contracts.Services;

// specs/headroom-setup-flow R2: makes sure the local Headroom proxy is answering before a prompt is
// routed through it, starting `headroom proxy` when it isn't. Shared (singleton) so concurrent runs
// wait on one start rather than each spawning their own proxy.
public interface IHeadroomProxyManager
{
    int Port { get; }

    // Null when the proxy is ready (already running, or started here); otherwise a user-facing
    // reason it couldn't be made ready.
    Task<string?> EnsureRunningAsync(CancellationToken cancellationToken = default);
}
