using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/headroom-setup-flow R2. A proxy started here is deliberately left running when Paarde
// exits: it's the same long-lived local service `headroom proxy` / `headroom wrap` expect, other
// tools may already be pointed at it, and the next Paarde launch simply finds it ready. Only a
// proxy that never became ready is stopped again, so a broken start doesn't leave a zombie behind.
public class HeadroomProxyManager : IHeadroomProxyManager
{
    private readonly IHeadroomService _headroomService;
    private readonly TimeSpan _startTimeout;
    private readonly TimeSpan _pollInterval;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public HeadroomProxyManager(IHeadroomService headroomService, TimeSpan? startTimeout = null, TimeSpan? pollInterval = null)
    {
        _headroomService = headroomService;
        _startTimeout = startTimeout ?? TimeSpan.FromSeconds(30);
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(500);
    }

    public int Port => HeadroomDefaults.ProxyPort;

    public async Task<string?> EnsureRunningAsync(CancellationToken cancellationToken = default)
    {
        if (await _headroomService.IsProxyReadyAsync(Port, cancellationToken))
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have finished starting it while this one waited on the gate.
            if (await _headroomService.IsProxyReadyAsync(Port, cancellationToken))
            {
                return null;
            }

            if (!_headroomService.IsInstalled())
            {
                return "Headroom isn't installed. Install it from Settings > Headroom, or turn off \"Route all prompts through Headroom\".";
            }

            var proxy = _headroomService.StartProxy(Port);
            if (proxy is null)
            {
                return $"Couldn't start the Headroom proxy (headroom proxy --port {Port}). Start it yourself, or turn off \"Route all prompts through Headroom\" in Settings.";
            }

            var deadline = DateTime.UtcNow + _startTimeout;
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(_pollInterval, cancellationToken);
                if (await _headroomService.IsProxyReadyAsync(Port, cancellationToken))
                {
                    return null;
                }
            }

            proxy.Dispose();
            return $"The Headroom proxy didn't become ready on port {Port} within {_startTimeout.TotalSeconds:0} seconds. Run `headroom proxy` in a terminal to see why, or turn off \"Route all prompts through Headroom\" in Settings.";
        }
        finally
        {
            _gate.Release();
        }
    }
}
