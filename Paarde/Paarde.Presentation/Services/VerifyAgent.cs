using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Services;

// One verify run's answer: the raw output to parse, the History run's id, or why there's nothing.
public sealed record VerifyAgentResult(string Output, string? RunId, string? Error = null, bool Cancelled = false)
{
    public static VerifyAgentResult WasCancelled { get; } = new(string.Empty, null, null, Cancelled: true);
}

// specs/spec-closed-loop R4.4: the "Ask the agent to verify" run, behind an interface so the Verify
// card can be tested without Claude Code.
public interface IVerifyAgent
{
    Task<VerifyAgentResult> RunAsync(string prompt, string workingDirectory, string title, CancellationToken cancellationToken);
}

// A separate, fresh run through the selected runner, like ReviewQuestionService: it doesn't resume
// the Build conversation or touch the Build run's proposals. It's recorded in History as a Verify
// run on its own, so the active Build session keeps its file.
public sealed class LlmVerifyAgent(ILlmRunner runner, IRunSessionStore sessions) : IVerifyAgent
{
    public async Task<VerifyAgentResult> RunAsync(string prompt, string workingDirectory, string title, CancellationToken cancellationToken)
    {
        LlmRunResult result;
        try
        {
            result = await runner.RunPromptAsync(prompt, workingDirectory, cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return VerifyAgentResult.WasCancelled;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return VerifyAgentResult.WasCancelled;
        }

        var runId = sessions.RecordStandaloneRun(workingDirectory, prompt,
            result.Success || string.IsNullOrWhiteSpace(result.ErrorMessage) ? result.Output : result.ErrorMessage, title, RunKind.Verify);
        return result.Success
            ? new VerifyAgentResult(result.Output, runId)
            : new VerifyAgentResult(string.Empty, runId,
                string.IsNullOrWhiteSpace(result.ErrorMessage) ? $"The agent run failed (exit code {result.ExitCode})." : result.ErrorMessage.Trim());
    }
}
