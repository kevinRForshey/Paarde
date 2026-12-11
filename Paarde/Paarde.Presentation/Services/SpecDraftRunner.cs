using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Models;
using Paarde.Core.Contracts.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Services;

// What a spec draft run produced: the document's full text, or why there isn't one.
public sealed record SpecDraftResult(string? Content, string? Error, bool Cancelled = false)
{
    public bool Succeeded => Content is not null;
}

// specs/sdd-workflow T14 (R4.2, R4.4, R4.5): runs one drafting or revising prompt through the
// shared prompt runner and takes the agent's proposed document. Nothing is written here: the
// caller decides whether to write the file or show a diff first. Afterwards the prompt and the
// proposals are cleared, so a draft never shows up in Review or the Build step.
public sealed class SpecDraftRunner(PromptViewModel prompt, IPromptResultStore results, ILogger? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    // The live run, for progress (elapsed time, streamed characters, the agent's text).
    public PromptViewModel Prompt { get; } = prompt;

    public bool IsRunning => Prompt.IsRunning;

    public async Task<SpecDraftResult> RunAsync(string promptText, string workingDirectory, string targetPath)
    {
        var fileName = Path.GetFileName(targetPath);
        try
        {
            Prompt.LoadLaunchRequest(new PromptLaunchRequest(promptText, workingDirectory, AutoRun: false, Kind: RunKind.SpecDraft));
            await Prompt.RunPromptCommand.ExecuteAsync(null);

            // Warning means the run was cancelled or timed out.
            if (Prompt.StatusSeverity == NotificationSeverity.Warning)
            {
                return Prompt.StatusMessage == "Prompt_RunCancelled".Resolve()
                    ? new SpecDraftResult(null, "Stopped. Nothing was changed.", Cancelled: true)
                    : new SpecDraftResult(null, Prompt.StatusMessage);
            }

            if (Pick(workingDirectory, targetPath) is { } content)
            {
                return new SpecDraftResult(content, null);
            }

            return new SpecDraftResult(null, Prompt.StatusSeverity == NotificationSeverity.Error && !string.IsNullOrWhiteSpace(Prompt.StatusMessage)
                ? Prompt.StatusMessage
                : $"The agent didn't write {fileName}. Try again, or write it yourself.");
        }
        // Boundary: the whole Claude Code run plus reading what it wrote. Logged; the message goes back to the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Drafting {FileName} failed.", fileName);
            return new SpecDraftResult(null, $"Couldn't draft {fileName}: {ex.Message}");
        }
        finally
        {
            Prompt.LoadLaunchRequest(new PromptLaunchRequest(string.Empty, workingDirectory, AutoRun: false));
            results.SetResult(string.Empty, [], workingDirectory);
        }
    }

    public void Cancel()
    {
        if (Prompt.CancelPromptCommand.CanExecute(null))
        {
            Prompt.CancelPromptCommand.Execute(null);
        }
    }

    // The proposal for the target file if there is one, otherwise the first Markdown proposal.
    private string? Pick(string workingDirectory, string targetPath) => PickDraft(results.Files, workingDirectory, targetPath);

    public static string? PickDraft(IEnumerable<ProposedFileChangeViewModel> files, string workingDirectory, string targetPath)
    {
        var target = Path.GetFullPath(targetPath);
        var markdown = files
            .Where(f => f.FilePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(f.ProposedContent))
            .ToList();
        var file = markdown.FirstOrDefault(f => string.Equals(Path.GetFullPath(Path.Combine(workingDirectory, f.FilePath)), target,
                       OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                   ?? markdown.FirstOrDefault();
        return file?.ProposedContent;
    }
}
