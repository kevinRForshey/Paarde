using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T5: the gate state machine, evaluated over in-memory files.
public class SpecGateTests
{
    private const string Req = "# R\n### R1 — x\n";
    private const string Des = "# D\n";
    private const string TasksOpen = "# T\n- [x] T1 done\n- [ ] T2 open\n- [ ] T3 open\n";
    private const string TasksDone = "# T\n- [x] T1 done\n";

    private static readonly SpecFolder Folder = SpecFolder.ForFolder(Path.Combine("root", "specs", "s"));

    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<string, string> _files = new();
    private readonly SpecStatus _status = new();

    private void File(SpecPhase phase, string text) => _files[Folder.PathFor(phase)!] = text;

    private void Approve(SpecPhase phase, int minutes = 0, string? text = null)
    {
        _status.SetApproval(phase, new PhaseApproval(T0.AddMinutes(minutes), SpecContentHash.ComputeFor(phase, text ?? _files[Folder.PathFor(phase)!])));
        MarkExists();
    }

    private void MarkExists() => _status.Exists = true;

    private GateResult Evaluate(SpecFolder? spec = null) =>
        SpecGate.Evaluate(spec ?? Folder, _status, p => _files.GetValueOrDefault(p));

    [Fact]
    public void EmptyFolderSuggestsRequirementsAndLocksTheRest()
    {
        var gate = Evaluate();

        Assert.Equal(SpecKind.Full, gate.Kind);
        Assert.Equal(PhaseStatus.Missing, gate[SpecPhase.Requirements].Status);
        Assert.False(gate[SpecPhase.Requirements].IsLocked);
        Assert.True(gate[SpecPhase.Design].IsLocked);
        Assert.Equal(SpecGate.ApproveRequirementsFirst, gate[SpecPhase.Design].LockedReason);
        Assert.True(gate[SpecPhase.Tasks].IsLocked);
        Assert.Equal(SpecGate.ApproveDesignFirst, gate[SpecPhase.Tasks].LockedReason);
        Assert.Equal(SpecPhase.Requirements, gate.SuggestedPhase);
        Assert.False(gate.CanBuild);
        Assert.Equal("Write the tasks first.", gate.BuildBlockedReason);
    }

    [Fact]
    public void ExistingSpecWithoutStatusFileIsAllDraft()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        File(SpecPhase.Tasks, TasksOpen);

        var gate = Evaluate();

        Assert.Equal(SpecKind.Full, gate.Kind);
        Assert.All(gate.Phases, p => Assert.Equal(PhaseStatus.Draft, p.Status));
        Assert.True(gate[SpecPhase.Design].IsLocked);
        Assert.True(gate[SpecPhase.Design].Exists);
        Assert.Equal(SpecPhase.Requirements, gate.SuggestedPhase);
        Assert.False(gate.CanBuild);
        Assert.Equal(SpecGate.ApproveDesignFirst, gate.BuildBlockedReason);
        Assert.Equal(2, gate.OpenTaskCount);
        Assert.Equal(3, gate.TaskCount);
        Assert.Equal(1, gate.DoneTaskCount);
    }

    // specs/ease-of-use T8 (R4.2): the phase to open so the spec can be built.
    [Fact]
    public void BlockingPhase_IsTheFirstUnapprovedPhase_AndNullOnceBuildable()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        File(SpecPhase.Tasks, TasksOpen);
        Assert.Equal(SpecPhase.Requirements, Evaluate().BlockingPhase);

        Approve(SpecPhase.Requirements);
        Assert.Equal(SpecPhase.Design, Evaluate().BlockingPhase);

        Approve(SpecPhase.Design, 1);
        Assert.Equal(SpecPhase.Tasks, Evaluate().BlockingPhase);

        Approve(SpecPhase.Tasks, 2);
        Assert.True(Evaluate().CanBuild);
        Assert.Null(Evaluate().BlockingPhase);
    }

    [Fact]
    public void BlockingPhase_IsNullWhenEveryTaskIsDone()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        File(SpecPhase.Tasks, TasksDone);
        Approve(SpecPhase.Requirements);
        Approve(SpecPhase.Design, 1);
        Approve(SpecPhase.Tasks, 2);

        Assert.False(Evaluate().CanBuild);
        Assert.Null(Evaluate().BlockingPhase);
    }

    [Fact]
    public void ApprovingInOrderUnlocksAndThenAllowsBuild()
    {
        File(SpecPhase.Requirements, Req);
        Approve(SpecPhase.Requirements);
        Assert.False(Evaluate()[SpecPhase.Design].IsLocked);
        Assert.Equal(SpecPhase.Design, Evaluate().SuggestedPhase);

        File(SpecPhase.Design, Des);
        Approve(SpecPhase.Design, 1);
        File(SpecPhase.Tasks, TasksOpen);
        var beforeTasks = Evaluate();
        Assert.False(beforeTasks[SpecPhase.Tasks].IsLocked);
        Assert.Equal("Approve the tasks first.", beforeTasks.BuildBlockedReason);

        Approve(SpecPhase.Tasks, 2);
        var gate = Evaluate();

        Assert.All(gate.Phases, p => Assert.Equal(PhaseStatus.Approved, p.Status));
        Assert.All(gate.Phases, p => Assert.False(p.NeedsReview));
        Assert.Equal(SpecPhase.Tasks, gate.SuggestedPhase);
        Assert.True(gate.CanBuild);
        Assert.Null(gate.BuildBlockedReason);
        Assert.NotNull(gate[SpecPhase.Tasks].Approval);
    }

    [Fact]
    public void EditingAnApprovedPhaseMarksItChangedAndDownstreamNeedsReview()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        File(SpecPhase.Tasks, TasksOpen);
        Approve(SpecPhase.Requirements);
        Approve(SpecPhase.Design, 1);
        Approve(SpecPhase.Tasks, 2);

        File(SpecPhase.Requirements, Req + "### R2 — new\n");
        var gate = Evaluate();

        Assert.Equal(PhaseStatus.Changed, gate[SpecPhase.Requirements].Status);
        Assert.Null(gate[SpecPhase.Requirements].LockedReason);
        Assert.False(gate[SpecPhase.Design].IsLocked);
        Assert.True(gate[SpecPhase.Design].NeedsReview);
        Assert.True(gate[SpecPhase.Tasks].NeedsReview);
        Assert.Equal(SpecPhase.Requirements, gate.SuggestedPhase);
        Assert.True(gate.CanBuild);
    }

    [Fact]
    public void ChangedTasksStillBuild()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        File(SpecPhase.Tasks, TasksOpen);
        Approve(SpecPhase.Requirements);
        Approve(SpecPhase.Design, 1);
        Approve(SpecPhase.Tasks, 2);
        File(SpecPhase.Tasks, TasksOpen.Replace("- [ ] T2", "- [x] T2"));

        var ticked = Evaluate();
        Assert.Equal(PhaseStatus.Approved, ticked[SpecPhase.Tasks].Status);
        Assert.Equal(1, ticked.OpenTaskCount);

        File(SpecPhase.Tasks, TasksOpen + "- [ ] T4 new\n");
        var gate = Evaluate();

        Assert.Equal(PhaseStatus.Changed, gate[SpecPhase.Tasks].Status);
        Assert.False(gate[SpecPhase.Tasks].NeedsReview);
        Assert.True(gate.CanBuild);
    }

    [Fact]
    public void LineEndingChangesDoNotCountAsChanges()
    {
        File(SpecPhase.Requirements, Req);
        Approve(SpecPhase.Requirements);
        File(SpecPhase.Requirements, Req.Replace("\n", "\r\n"));

        Assert.Equal(PhaseStatus.Approved, Evaluate()[SpecPhase.Requirements].Status);
    }

    [Fact]
    public void ReapprovingUpstreamLaterMakesDownstreamNeedReview()
    {
        File(SpecPhase.Requirements, Req);
        File(SpecPhase.Design, Des);
        Approve(SpecPhase.Design, 1);
        Approve(SpecPhase.Requirements, 5);

        var gate = Evaluate();

        Assert.Equal(PhaseStatus.Approved, gate[SpecPhase.Design].Status);
        Assert.True(gate[SpecPhase.Design].NeedsReview);
        Assert.False(gate[SpecPhase.Requirements].NeedsReview);
    }

    [Fact]
    public void ApprovalOfADeletedFileReadsAsMissing()
    {
        File(SpecPhase.Requirements, Req);
        Approve(SpecPhase.Requirements);
        _files.Clear();

        var gate = Evaluate();

        Assert.Equal(PhaseStatus.Missing, gate[SpecPhase.Requirements].Status);
        Assert.Null(gate[SpecPhase.Requirements].Approval);
        Assert.True(gate[SpecPhase.Design].IsLocked);
    }

    [Fact]
    public void QuickSpecSkipsRequirementsAndDesign()
    {
        _status.Kind = SpecKind.Quick;
        MarkExists();

        var empty = Evaluate();
        Assert.Equal(SpecKind.Quick, empty.Kind);
        Assert.Equal(PhaseStatus.Skipped, empty[SpecPhase.Requirements].Status);
        Assert.Equal(PhaseStatus.Skipped, empty[SpecPhase.Design].Status);
        Assert.False(empty[SpecPhase.Design].Exists);
        Assert.False(empty[SpecPhase.Tasks].IsLocked);
        Assert.Equal(SpecPhase.Tasks, empty.SuggestedPhase);

        File(SpecPhase.Tasks, TasksOpen);
        Approve(SpecPhase.Tasks);
        Assert.True(Evaluate().CanBuild);
    }

    [Fact]
    public void FolderWithOnlyTasksAndNoStatusFileIsTreatedAsQuick()
    {
        File(SpecPhase.Tasks, TasksOpen);

        var gate = Evaluate();

        Assert.Equal(SpecKind.Quick, gate.Kind);
        Assert.Equal(PhaseStatus.Draft, gate[SpecPhase.Tasks].Status);
        Assert.False(gate[SpecPhase.Tasks].IsLocked);
        Assert.Equal("Approve the tasks first.", gate.BuildBlockedReason);
    }

    [Fact]
    public void StatusFileKindFullOverridesInference()
    {
        File(SpecPhase.Tasks, TasksOpen);
        MarkExists();

        var gate = Evaluate();

        Assert.Equal(SpecKind.Full, gate.Kind);
        Assert.True(gate[SpecPhase.Tasks].IsLocked);
    }

    [Fact]
    public void SingleDocumentNeedsNoApproval()
    {
        var doc = SpecFolder.ForDocument("ROADMAP.md", "ROADMAP.md");
        _files["ROADMAP.md"] = TasksOpen;
        _status.SetApproval(SpecPhase.Tasks, new PhaseApproval(T0, "stale"));

        var gate = Evaluate(doc);

        Assert.Equal(SpecKind.SingleDocument, gate.Kind);
        Assert.Equal(PhaseStatus.Skipped, gate[SpecPhase.Requirements].Status);
        Assert.Equal(PhaseStatus.Draft, gate[SpecPhase.Tasks].Status);
        Assert.False(gate[SpecPhase.Tasks].IsLocked);
        Assert.True(gate.CanBuild);
        Assert.Equal(SpecPhase.Tasks, gate.SuggestedPhase);
    }

    [Theory]
    [InlineData(TasksDone, "Every task is done.")]
    [InlineData("# T\nno tasks here\n", "The task list has no tasks yet.")]
    public void SingleDocumentWithNothingOpenCannotBuild(string text, string reason)
    {
        var doc = SpecFolder.ForDocument("TODO.md", "TODO.md");
        _files["TODO.md"] = text;

        var gate = Evaluate(doc);

        Assert.False(gate.CanBuild);
        Assert.Equal(reason, gate.BuildBlockedReason);
    }

    [Fact]
    public void UnreadableSingleDocumentSaysSo()
    {
        var gate = Evaluate(SpecFolder.ForDocument("TODO.md", "TODO.md"));

        Assert.Equal("This task list can't be read.", gate.BuildBlockedReason);
    }

    [Fact]
    public void ApprovedTasksWithEverythingDoneCannotBuild()
    {
        _status.Kind = SpecKind.Quick;
        File(SpecPhase.Tasks, TasksDone);
        Approve(SpecPhase.Tasks);

        var gate = Evaluate();

        Assert.False(gate.CanBuild);
        Assert.Equal("Every task is done.", gate.BuildBlockedReason);
    }

    [Fact]
    public void EvaluateReadsFromDisk()
    {
        var dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;
        try
        {
            var spec = SpecFolder.ForFolder(dir);
            System.IO.File.WriteAllText(spec.RequirementsPath, Req);

            var gate = SpecGate.Evaluate(spec, SpecStatusFile.Read(dir));

            Assert.Equal(PhaseStatus.Draft, gate[SpecPhase.Requirements].Status);
            Assert.Equal(PhaseStatus.Missing, gate[SpecPhase.Design].Status);
            Assert.Null(SpecGate.ReadFileOrNull(Path.Combine(dir, "nope.md")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
