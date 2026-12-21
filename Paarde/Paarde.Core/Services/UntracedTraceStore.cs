using Paarde.Core.Contracts.Services;

namespace Paarde.Core.Services;

// specs/code-mode T14 (R5.5, R5.9), design §4. The Code session's view of the shared trace store. The
// shared store reads the spec folder and tasks from the Spec session's result, so a Code apply after a
// traced Build run would otherwise be written into that task's trace.json. Every apply is recorded as
// untraced instead, which keeps the one Undo stack (backups and apply history are shared) in step.
public sealed class UntracedTraceStore(ITraceStore inner) : ITraceStore
{
    public bool IsTracing => false;

    public event EventHandler<string>? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }

    public void RecordApply(IReadOnlyList<TracedFile> files) => inner.RecordUntracedApply();

    public void RecordUntracedApply() => inner.RecordUntracedApply();

    public void RecordManual(string specFolder, string taskId, IReadOnlyList<ChangedFile> files) => inner.RecordManual(specFolder, taskId, files);

    public void RemoveLastApply() => inner.RemoveLastApply();

    public void RemoveSessionApplies() => inner.RemoveSessionApplies();
}
