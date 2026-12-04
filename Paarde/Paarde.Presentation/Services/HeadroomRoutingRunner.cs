using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/headroom-setup-flow R3: wraps the registered ILlmRunner (LlmRunnerSelector). When "Route
// all prompts through Headroom" is on, the options providers already point both runners at the
// proxy; this makes sure the proxy is actually up first and, if it can't be, fails the run with an
// actionable message instead of letting the prompt silently go straight to Anthropic (or hit a
// connection-refused error that doesn't say why).
public class HeadroomRoutingRunner : ILlmRunner
{
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IHeadroomProxyManager _proxyManager;
    private readonly ILlmRunner _inner;

    public HeadroomRoutingRunner(ILocalSettingsService localSettingsService, IHeadroomProxyManager proxyManager, ILlmRunner inner)
    {
        _localSettingsService = localSettingsService;
        _proxyManager = proxyManager;
        _inner = inner;
    }

    public Task<bool> IsAvailableAsync() => _inner.IsAvailableAsync();

    public async Task<LlmRunResult> RunPromptAsync(string prompt, string? workingDirectory = null, Action<string>? onTextDelta = null, Action<string>? onToolActivity = null, string? resumeSessionId = null, CancellationToken cancellationToken = default)
    {
        if (await _localSettingsService.ReadSettingAsync<bool?>(HeadroomSettingsKeys.RouteAllPrompts) == true)
        {
            var error = await _proxyManager.EnsureRunningAsync(cancellationToken);
            if (error is not null)
            {
                return new LlmRunResult { Success = false, ErrorMessage = error };
            }
        }

        return await _inner.RunPromptAsync(prompt, workingDirectory, onTextDelta, onToolActivity, resumeSessionId, cancellationToken);
    }
}
