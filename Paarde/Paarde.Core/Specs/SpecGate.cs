using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// One phase's state. A locked phase can still be viewed and edited when its file exists; locking
// only disables drafting with the agent and approving (specs/sdd-workflow design, R2.3).
public sealed record PhaseState(
    SpecPhase Phase,
    PhaseStatus Status,
    bool IsLocked,
    string? LockedReason,
    bool NeedsReview,
    PhaseApproval? Approval)
{
    public bool Exists => Status is not (PhaseStatus.Missing or PhaseStatus.Skipped);

    public bool IsApproved => Status is PhaseStatus.Approved or PhaseStatus.Changed;
}

// specs/spec-closed-loop R4.7, R4.9: whether the spec was closed through Verify, and whether what it
// verified still holds.
public enum SpecClosure
{
    Open,
    Done,
    DoneWithExceptions,
    Reopened,
}

public sealed record GateResult(
    SpecKind Kind,
    IReadOnlyList<PhaseState> Phases,
    SpecPhase SuggestedPhase,
    bool CanBuild,
    string? BuildBlockedReason,
    int OpenTaskCount,
    int TaskCount)
{
    public PhaseState this[SpecPhase phase] => Phases[(int)phase];

    public int DoneTaskCount => TaskCount - OpenTaskCount;

    public SpecClosure Closure { get; init; } = SpecClosure.Open;

    public bool IsClosed => Closure is SpecClosure.Done or SpecClosure.DoneWithExceptions;

    // specs/ease-of-use R4.2: the phase to open so the spec can be built: the first phase that
    // isn't approved, or Tasks when the approved list has no tasks. Null when the spec can be
    // built, or when every task is done (nothing is blocking, there's just nothing left).
    public SpecPhase? BlockingPhase =>
        CanBuild || (TaskCount > 0 && OpenTaskCount == 0) ? null : SuggestedPhase;
}

// specs/sdd-workflow R2, R3.2: the state machine behind every Spec-step button. A pure function of
// the spec, its spec.json and the current file contents.
public static class SpecGate
{
    public const string ApproveRequirementsFirst = "Approve the requirements first.";

    public const string ApproveDesignFirst = "Approve the design first.";

    private static readonly SpecPhase[] Order = [SpecPhase.Requirements, SpecPhase.Design, SpecPhase.Tasks];

    public static GateResult Evaluate(SpecFolder spec, SpecStatus status) => Evaluate(spec, status, ReadFileOrNull);

    // readFile returns a document's text, or null when it doesn't exist or can't be read.
    public static GateResult Evaluate(SpecFolder spec, SpecStatus status, Func<string, string?> readFile)
    {
        var texts = Order.ToDictionary(p => p, p => spec.PathFor(p) is { Length: > 0 } path ? readFile(path) : null);
        var kind = KindOf(spec, status, texts);

        var phases = new List<PhaseState>(3);
        foreach (var phase in Order)
        {
            var phaseStatus = StatusOf(phase, kind, texts[phase], status.GetApproval(phase));
            var (locked, reason) = LockOf(phase, kind, phases);
            phases.Add(new PhaseState(phase, phaseStatus, locked, reason, false,
                phaseStatus is PhaseStatus.Approved or PhaseStatus.Changed ? status.GetApproval(phase) : null));
        }

        for (var i = 0; i < phases.Count; i++)
        {
            if (phases[i].Status == PhaseStatus.Approved && NeedsReview(phases[i], phases.Take(i)))
            {
                phases[i] = phases[i] with { NeedsReview = true };
            }
        }

        var (open, total) = CountTasks(texts[SpecPhase.Tasks]);
        var blocked = BuildBlockedReason(kind, phases[(int)SpecPhase.Tasks], open, total);

        var suggested = phases.FirstOrDefault(p => p.Status is not (PhaseStatus.Approved or PhaseStatus.Skipped))?.Phase
            ?? SpecPhase.Tasks;

        return new GateResult(kind, phases, suggested, blocked is null, blocked, open, total)
        {
            Closure = ClosureOf(status, texts),
        };
    }

    // R4.9: a closed spec reopens when the document it verified no longer hashes the same.
    private static SpecClosure ClosureOf(SpecStatus status, Dictionary<SpecPhase, string?> texts)
    {
        if (status.Verification is not { IsClosed: true } closed)
        {
            return SpecClosure.Open;
        }

        var current = VerifiedDocumentHash(texts[SpecPhase.Requirements], texts[SpecPhase.Tasks]);
        if (!string.Equals(current, closed.RequirementsSha256, StringComparison.OrdinalIgnoreCase))
        {
            return SpecClosure.Reopened;
        }

        return closed.Verdict == SpecVerdict.DoneWithExceptions ? SpecClosure.DoneWithExceptions : SpecClosure.Done;
    }

    // The document a close verifies: requirements.md, or tasks.md in a quick spec that has none.
    // Null when neither exists.
    public static string? VerifiedDocumentHash(string? requirementsText, string? tasksText) =>
        requirementsText is not null ? SpecContentHash.ComputeFor(SpecPhase.Requirements, requirementsText)
        : tasksText is not null ? SpecContentHash.ComputeFor(SpecPhase.Tasks, tasksText)
        : null;

    public static string? ReadFileOrNull(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A spec with no spec.json that has only tasks.md is treated as a quick spec, so task lists
    // made before Epic 36 (specs/<name>/tasks.md alone) still build after one approval (R2.8).
    private static SpecKind KindOf(SpecFolder spec, SpecStatus status, Dictionary<SpecPhase, string?> texts)
    {
        if (spec.IsSingleDocument)
        {
            return SpecKind.SingleDocument;
        }

        if (status.Exists)
        {
            return status.Kind == SpecKind.Quick ? SpecKind.Quick : SpecKind.Full;
        }

        return texts[SpecPhase.Requirements] is null && texts[SpecPhase.Design] is null && texts[SpecPhase.Tasks] is not null
            ? SpecKind.Quick
            : SpecKind.Full;
    }

    private static PhaseStatus StatusOf(SpecPhase phase, SpecKind kind, string? text, PhaseApproval? approval)
    {
        if (phase != SpecPhase.Tasks && kind is SpecKind.Quick or SpecKind.SingleDocument)
        {
            return PhaseStatus.Skipped;
        }

        if (text is null)
        {
            return PhaseStatus.Missing;
        }

        if (approval is null || kind == SpecKind.SingleDocument)
        {
            return PhaseStatus.Draft;
        }

        return string.Equals(approval.Sha256, SpecContentHash.ComputeFor(phase, text), StringComparison.OrdinalIgnoreCase)
            ? PhaseStatus.Approved
            : PhaseStatus.Changed;
    }

    private static (bool Locked, string? Reason) LockOf(SpecPhase phase, SpecKind kind, List<PhaseState> earlier)
    {
        if (phase == SpecPhase.Requirements || kind == SpecKind.SingleDocument)
        {
            return (false, null);
        }

        var upstream = earlier[^1];
        if (upstream.Status is PhaseStatus.Approved or PhaseStatus.Changed or PhaseStatus.Skipped)
        {
            return (false, null);
        }

        return (true, upstream.Phase == SpecPhase.Requirements ? ApproveRequirementsFirst : ApproveDesignFirst);
    }

    // R2.6: an approved phase needs review when something it was built on changed after it was approved.
    private static bool NeedsReview(PhaseState phase, IEnumerable<PhaseState> upstream) =>
        upstream.Any(u => u.Status == PhaseStatus.Changed ||
                          (u.Approval is not null && phase.Approval is not null && u.Approval.ApprovedAt > phase.Approval.ApprovedAt));

    private static string? BuildBlockedReason(SpecKind kind, PhaseState tasks, int open, int total)
    {
        if (tasks.Status == PhaseStatus.Missing)
        {
            return kind == SpecKind.SingleDocument ? "This task list can't be read." : "Write the tasks first.";
        }

        if (kind != SpecKind.SingleDocument && !tasks.IsApproved)
        {
            return tasks.LockedReason ?? "Approve the tasks first.";
        }

        if (total == 0)
        {
            return "The task list has no tasks yet.";
        }

        return open == 0 ? "Every task is done." : null;
    }

    private static (int Open, int Total) CountTasks(string? tasksText)
    {
        if (tasksText is null)
        {
            return (0, 0);
        }

        var leaves = TaskIdAssigner.LeafTasks(SpecParser.Parse(tasksText));
        return (leaves.Count(i => i.Checked != true), leaves.Count);
    }
}
