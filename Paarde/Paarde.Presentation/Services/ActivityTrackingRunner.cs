using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// Shows "Claude is thinking…" in the shell for every agent call, whoever makes it (the flow's
// steps, the tutorial, an editor tab, review questions): it wraps the registered ILlmRunner, as
// CostRecordingRunner does, rather than each caller registering its own activity.
public sealed class ActivityTrackingRunner : ILlmRunner
{
    public const string ThinkingText = "Claude is thinking…";

    private readonly ILlmRunner _inner;
    private readonly IBackgroundActivity _activity;

    public ActivityTrackingRunner(ILlmRunner inner, IBackgroundActivity activity)
    {
        _inner = inner;
        _activity = activity;
    }

    public Task<bool> IsAvailableAsync() => _inner.IsAvailableAsync();

    public async Task<LlmRunResult> RunPromptAsync(string prompt, string? workingDirectory = null, Action<string>? onTextDelta = null, Action<string>? onToolActivity = null, string? resumeSessionId = null, CancellationToken cancellationToken = default)
    {
        using var _ = _activity.Begin(ThinkingText);
        return await _inner.RunPromptAsync(prompt, workingDirectory, onTextDelta, onToolActivity, resumeSessionId, cancellationToken);
    }
}
