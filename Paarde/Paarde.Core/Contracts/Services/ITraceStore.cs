namespace Paarde.Core.Contracts.Services;

// One file an apply wrote: its path relative to the project root, and its content before and after.
public sealed record TracedFile(string Path, string Before, string After);

// specs/spec-closed-loop R2.1, R2.2: records which files each apply wrote for which spec tasks, in the
// spec folder's trace.json. A singleton, because it keeps this session's applies in order so Undo can
// take back the latest one and Revert all can take back every one.
public interface ITraceStore
{
    // True when the current result was built for spec tasks, so an apply has something to record.
    bool IsTracing { get; }

    // Called once for each apply that wrote at least one file, tracing or not, so it stays in step
    // with the apply history's undo stack.
    void RecordApply(IReadOnlyList<TracedFile> files);

    // specs/code-mode T14 (R5.5, R5.9): an apply that isn't for any spec task (a Code-mode apply). It
    // writes no trace.json, but takes its place on the stack so Undo pops it and not the apply before.
    void RecordUntracedApply();

    // The latest recorded apply was undone.
    void RemoveLastApply();

    // Every apply this session was reverted.
    void RemoveSessionApplies();

    // Raised after trace.json changes, with the spec folder it changed in.
    event EventHandler<string>? Changed;
}
