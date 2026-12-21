namespace Paarde.Presentation.Models;

// specs/code-mode T20 (R9.3, R9.8): a task being edited by hand. Saved per project folder until Mark
// done or Stop. SpecFolder is the spec's folder; SnapshotRef is IWorkingTreeSnapshot's ref.
public sealed record ManualTask(
    string SpecFolder,
    string TaskId,
    string TaskText,
    IReadOnlyList<string> RequirementIds,
    DateTimeOffset StartedAt,
    string SnapshotRef);
