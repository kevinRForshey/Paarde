namespace Paarde.Presentation.Contracts.Services;

// specs/ease-of-use R3: the last applied, uncommitted batch of changes in the guided flow, and the
// spec tasks that apply ticked. Build step and quick run record it; Save clears it after a commit.
public sealed record FlowUndoBatch(IReadOnlyList<string> Files, IReadOnlyList<string> TaskIds, string? SpecPath);

public sealed record FlowUndoOutcome(int Restored, int Failed, int Unticked, string Message);

public interface IFlowUndoService
{
    FlowUndoBatch? Batch { get; }

    bool HasBatch { get; }

    event EventHandler? Changed;

    // Replaces the batch: a newer apply is the one Undo undoes.
    void Record(IReadOnlyList<string> files, string? specPath);

    // Adds tasks ticked for the recorded batch (the Build step ticks after the apply).
    void AddTickedTasks(IReadOnlyList<string> taskIds);

    // R3.5: after a commit there's nothing to undo here (Tools ▸ History keeps Revert all).
    void Clear();

    // Asks first, restores the files, unticks the tasks. Null when cancelled or there's no batch.
    Task<FlowUndoOutcome?> UndoAsync();
}
