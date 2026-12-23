using Paarde.Presentation.Services;

namespace Paarde.Presentation.Models;

// specs/code-mode T4 (R5.8): what sets one session's PromptViewModel apart from the other's.
// SettingsKeyPrefix keeps each session's saved prompt text and attached paths apart (timeout, preset
// and depth stay shared). OwnsWorkingDirectory: only the Spec session's prompt calls
// IWorkingDirectoryContext.SetCurrent; the Code session's follows it, so only the flow sets the project.
public sealed record PromptSessionOptions(string SettingsKeyPrefix, bool OwnsWorkingDirectory)
{
    // What DI builds when no options are passed: the prompt exactly as it was before Code mode.
    public static PromptSessionOptions Spec { get; } = new(string.Empty, OwnsWorkingDirectory: true);

    public static PromptSessionOptions Code { get; } = new(WorkModeSettingsKeys.CodePromptPrefix, OwnsWorkingDirectory: false);
}
