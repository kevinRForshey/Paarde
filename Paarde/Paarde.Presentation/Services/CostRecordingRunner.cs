using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/ease-of-use R6.3, T21: records every agent run in AgentCostLedger. It wraps the registered
// ILlmRunner rather than sitting in PromptViewModel (design §6), because the tutorial, the editor
// tab and ReviewQuestionService call the runner directly. A run counts toward the open spec when it
// ran in that spec's project.
public sealed class CostRecordingRunner : ILlmRunner
{
    private readonly ILlmRunner _inner;
    private readonly AgentCostLedger _ledger;
    private readonly Func<IFlowSpecSource?> _specSource;

    public CostRecordingRunner(ILlmRunner inner, AgentCostLedger ledger, Func<IFlowSpecSource?> specSource)
    {
        _inner = inner;
        _ledger = ledger;
        _specSource = specSource;
    }

    public Task<bool> IsAvailableAsync() => _inner.IsAvailableAsync();

    public async Task<LlmRunResult> RunPromptAsync(string prompt, string? workingDirectory = null, Action<string>? onTextDelta = null, Action<string>? onToolActivity = null, string? resumeSessionId = null, CancellationToken cancellationToken = default)
    {
        var result = await _inner.RunPromptAsync(prompt, workingDirectory, onTextDelta, onToolActivity, resumeSessionId, cancellationToken);
        _ledger.Add(workingDirectory, SpecIn(workingDirectory), result);
        return result;
    }

    private string? SpecIn(string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory))
        {
            return null;
        }

        var spec = _specSource()?.OpenSpecPath;
        var root = workingDirectory.TrimEnd('/', '\\');
        return spec is not null && spec.StartsWith(root, StringComparison.Ordinal) && spec.Length > root.Length && spec[root.Length] is '/' or '\\'
            ? spec
            : null;
    }
}
