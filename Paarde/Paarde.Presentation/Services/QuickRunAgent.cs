using Paarde.Core.Models;
using Paarde.Core.Contracts.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Services;

// What one agent run proposed: the file changes, or why there are none.
public sealed record QuickAgentResult(IReadOnlyList<ProposedFileChangeViewModel> Files, string? Error = null, bool Cancelled = false)
{
    public bool Succeeded => Error is null && !Cancelled;

    public static QuickAgentResult Failed(string error) => new([], error);

    public static QuickAgentResult WasCancelled { get; } = new([], null, Cancelled: true);
}

// specs/quick-run R1.3: one agent run for Quick run, behind an interface so the pipeline can be
// tested without Claude Code.
public interface IQuickRunAgent
{
    // The live run, for the progress card (elapsed time, streamed text). Null in tests.
    PromptViewModel? Prompt { get; }

    Task<QuickAgentResult> RunAsync(string promptText, string workingDirectory, RunKind kind, string? title, CancellationToken cancellationToken);
}

// Runs the prompt through the shared PromptViewModel, the same runner the Build step and spec
// drafting use, so the run is recorded in History and shows its live output on the card.
public sealed class PromptQuickRunAgent(PromptViewModel prompt, IPromptResultStore results) : IQuickRunAgent
{
    public PromptViewModel? Prompt => prompt;

    public async Task<QuickAgentResult> RunAsync(string promptText, string workingDirectory, RunKind kind, string? title, CancellationToken cancellationToken)
    {
        if (prompt.IsRunning)
        {
            return QuickAgentResult.Failed("The agent is already running. Wait for it to finish, then try again.");
        }

        // The previous run's proposals would otherwise be read back as this run's.
        results.SetResult(string.Empty, [], workingDirectory);
        prompt.LoadLaunchRequest(new PromptLaunchRequest(promptText, workingDirectory, AutoRun: false, title, Kind: kind));
        using var registration = cancellationToken.Register(() =>
        {
            if (prompt.CancelPromptCommand.CanExecute(null))
            {
                prompt.CancelPromptCommand.Execute(null);
            }
        });

        await prompt.RunPromptCommand.ExecuteAsync(null);

        if (cancellationToken.IsCancellationRequested)
        {
            return QuickAgentResult.WasCancelled;
        }

        // Warning is a cancel or a timeout; Error is a failed run or a missing CLI.
        if (prompt.StatusSeverity is NotificationSeverity.Warning or NotificationSeverity.Error)
        {
            return prompt.StatusMessage == "Prompt_RunCancelled".Resolve()
                ? QuickAgentResult.WasCancelled
                : QuickAgentResult.Failed(string.IsNullOrWhiteSpace(prompt.StatusMessage) ? "The agent run failed." : prompt.StatusMessage);
        }

        return new QuickAgentResult(results.Files.ToList());
    }
}
