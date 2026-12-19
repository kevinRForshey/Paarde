namespace Paarde.Presentation.Models;

public enum PromptContextKind
{
    File,
    Selection,
    Task,
}

// specs/code-mode T12 (R5.2, R9.5): one piece of context the Code session's prompt carries, shown as
// a removable chip above the input. Label is what the chip shows; Context is what the agent is sent.
public sealed record PromptContextChip(PromptContextKind Kind, string Label, string Context);
