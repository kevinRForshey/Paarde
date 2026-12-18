using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/spec-closed-loop T11 (R3.4, R3.5): the Impact dialog's model and the approval it guards.
public class ChangeImpactViewModelTests : IDisposable
{
    private const string Approved = "### R1 — List\n\n- **R1.1** Show the rows.\n- **R1.2** Sort the rows.\n\n### R2 — Export\n\n- **R2.1** Export to CSV.\n";
    private const string Tasks = "- [x] T1 Rows _(R1.1)_\n- [x] T2 Sort _(R1.2)_\n- [ ] T3 Rows again _(R1.1)_\n- [x] T4 Export _(R2.1)_\n";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeImpact_").FullName, "todo");
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeImpactDialog _impact = new();
    private readonly List<IReadOnlyDictionary<string, string>> _reopened = [];

    public ChangeImpactViewModelTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private sealed class FakeImpactDialog : IChangeImpactDialog
    {
        public ChangeImpactOutcome Outcome { get; set; } = ChangeImpactOutcome.ApproveOnly;

        public ChangeImpactViewModel? Shown { get; private set; }

        public Action<ChangeImpactViewModel>? BeforeAnswer { get; set; }

        public Task<ChangeImpactOutcome> ShowAsync(ChangeImpactViewModel impact)
        {
            Shown = impact;
            BeforeAnswer?.Invoke(impact);
            return Task.FromResult(Outcome);
        }
    }

    private SpecFolder Spec => SpecFolder.ForFolder(_folder);

    private void Write(SpecPhase phase, string text) => File.WriteAllText(Spec.PathFor(phase)!, text);

    private SpecWorkspaceViewModel Open() => new(Spec, _dialogs, new FakeUiDispatcher(), new FakeSpecFolderWatcher(), () => Now)
    {
        ImpactDialog = _impact,
        ReopenTasks = notes =>
        {
            _reopened.Add(notes);
            return Task.FromResult(notes.Count);
        },
    };

    // Requirements approved as Approved, then edited to `edited`.
    private async Task<SpecWorkspaceViewModel> ApprovedThenEdited(string edited)
    {
        Write(SpecPhase.Requirements, Approved);
        Write(SpecPhase.Tasks, Tasks);
        using (var first = Open())
        {
            Assert.True(await first.ApproveAsync(SpecPhase.Requirements));
        }

        Assert.Null(_impact.Shown);
        Write(SpecPhase.Requirements, edited);
        return Open();
    }

    private static string Edited => Approved
        .Replace("Show the rows.", "Show the rows, ten at a time.")
        .Replace("- **R2.1** Export to CSV.", "- **R2.1** Export to CSV.\n- **R2.2** Export to JSON.");

    [Fact]
    public async Task ChangedRequirementsShowTheirRowsAndTheDoneTasksTheyTouch()
    {
        using var ws = await ApprovedThenEdited(Edited);

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));

        var impact = _impact.Shown!;
        Assert.Equal(["R1.1 Changed", "R2.2 New"], impact.Changes.Select(c => $"{c.Id} {c.KindText}"));
        Assert.Equal(("Show the rows.", "Show the rows, ten at a time."), (impact.Changes[0].OldText, impact.Changes[0].NewText));
        Assert.False(impact.Changes[1].HasOldText);

        // T3 is open, so not affected; T2 and T4 refer to unchanged requirements.
        var task = Assert.Single(impact.Tasks);
        Assert.Equal(("T1", "Rows", "R1.1 changed"), (task.Id, task.Title, task.ReasonText));
        Assert.True(task.IsSelected);
        Assert.Equal("Reopen 1 task and approve", impact.ReopenButtonText);
        Assert.Equal(["R2.2"], impact.NotPlanned);
        Assert.Contains("1 changed, 1 new", impact.Summary);
    }

    [Fact]
    public async Task UntickingATaskLeavesItOutAndRenamesTheButton()
    {
        using var ws = await ApprovedThenEdited(Approved.Replace("Show the rows.", "Show rows.").Replace("Sort the rows.", "Sort rows."));
        _impact.Outcome = ChangeImpactOutcome.ReopenAndApprove;
        _impact.BeforeAnswer = impact =>
        {
            Assert.Equal("Reopen 2 tasks and approve", impact.ReopenButtonText);
            impact.Tasks.Single(t => t.Id == "T2").IsSelected = false;
            Assert.Equal((1, "Reopen 1 task and approve"), (impact.SelectedCount, impact.ReopenButtonText));
        };

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));

        var notes = Assert.Single(_reopened);
        Assert.Equal(["T1"], notes.Keys);
        Assert.Equal("_2026-12-18: Reopened — R1.1 changed._", notes["T1"]);
        Assert.NotNull(SpecStatusFile.Read(_folder).GetApproval(SpecPhase.Requirements));
    }

    [Fact]
    public async Task ApproveOnlyReopensNothing()
    {
        using var ws = await ApprovedThenEdited(Edited);

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));

        Assert.Empty(_reopened);
        Assert.Equal(SpecContentHash.Compute("Show the rows, ten at a time."), SpecStatusFile.Read(_folder).RequirementHashes!["R1.1"]);
    }

    [Fact]
    public async Task CancelApprovesNothing()
    {
        using var ws = await ApprovedThenEdited(Edited);
        _impact.Outcome = ChangeImpactOutcome.Cancel;

        Assert.False(await ws.ApproveAsync(SpecPhase.Requirements));

        Assert.Empty(_reopened);
        var status = SpecStatusFile.Read(_folder);
        Assert.Equal(SpecContentHash.Compute("Show the rows."), status.RequirementHashes!["R1.1"]);
        Assert.NotEqual(SpecContentHash.ComputeFor(SpecPhase.Requirements, Edited), status.GetApproval(SpecPhase.Requirements)?.Sha256);
    }

    [Fact]
    public async Task RemovedRequirementShowsItsOldTextAndAffectsItsTasks()
    {
        using var ws = await ApprovedThenEdited(Approved.Replace("- **R2.1** Export to CSV.\n", "- **R2.2** Export to JSON.\n"));

        await ws.ApproveAsync(SpecPhase.Requirements);

        var removed = _impact.Shown!.Changes.Single(c => c.Id == "R2.1");
        Assert.Equal(("Removed", "Export to CSV.", false), (removed.KindText, removed.OldText, removed.HasNewText));
        Assert.Equal(("T4", "R2.1 removed"), (_impact.Shown.Tasks.Single().Id, _impact.Shown.Tasks.Single().ReasonText));
    }

    [Fact]
    public async Task NoDialogWithoutRecordedHashesOrChanges()
    {
        Write(SpecPhase.Requirements, Approved);
        using (var ws = Open())
        {
            Assert.True(await ws.ApproveAsync(SpecPhase.Requirements)); // first approval: nothing recorded yet
        }

        using (var ws = Open())
        {
            ws.Unapprove(SpecPhase.Requirements);
            Assert.True(await ws.ApproveAsync(SpecPhase.Requirements)); // same text again
        }

        Assert.Null(_impact.Shown);
    }

    [Fact]
    public void MissingOldTextSaysSo()
    {
        var row = new RequirementChangeRow(new RequirementChange("R1", RequirementChangeKind.Changed, null, "New."));

        Assert.Equal(ChangeImpactViewModel.NotRecorded, row.OldText);
        Assert.Equal("R1 changed from: (previous text not recorded). To: New.", row.AccessibleName);
    }

    // T12 (R3.6): Requirements approved, then Tasks approved, then requirements edited.
    private async Task<SpecWorkspaceViewModel> TasksApprovedThenRequirementsEdited(bool forgetHashes = false)
    {
        Write(SpecPhase.Requirements, Approved);
        Write(SpecPhase.Design, "# Design\n\nA list and an exporter.\n");
        Write(SpecPhase.Tasks, Tasks);
        using (var ws = Open())
        {
            Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));
            Assert.True(await ws.ApproveAsync(SpecPhase.Design));
            Assert.True(await ws.ApproveAsync(SpecPhase.Tasks));
        }

        if (forgetHashes)
        {
            var status = SpecStatusFile.Read(_folder);
            status.RequirementHashes = null;
            status.RequirementTexts = null;
            SpecStatusFile.Write(_folder, status);
        }

        Write(SpecPhase.Requirements, Edited);
        return Open();
    }

    [Fact]
    public async Task DoneTasksTouchedByUnapprovedChangesGetAChip()
    {
        using var ws = await TasksApprovedThenRequirementsEdited();
        var tasks = ws[SpecPhase.Tasks];

        Assert.True(tasks.NeedsReview);
        var marked = Assert.Single(tasks.Checklist, r => r.HasRequirementChange);
        Assert.Equal(("T1 Rows", "Requirement changed: R1.1"), (marked.Title, marked.RequirementChangeText));
        Assert.Equal("2 requirements changed (R1.1, R2.2); 1 done task is marked", tasks.RequirementChangeText);
        Assert.EndsWith("2 requirements changed (R1.1, R2.2); 1 done task is marked", tasks.StatusText);
    }

    [Fact]
    public async Task ApprovingTheRequirementsClearsTheChips()
    {
        using var ws = await TasksApprovedThenRequirementsEdited();

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));

        Assert.DoesNotContain(ws[SpecPhase.Tasks].Checklist, r => r.HasRequirementChange);
        Assert.Null(ws[SpecPhase.Tasks].RequirementChangeText);
    }

    [Fact]
    public async Task WithoutRecordedHashesTheBannerStays()
    {
        using var ws = await TasksApprovedThenRequirementsEdited(forgetHashes: true);
        var tasks = ws[SpecPhase.Tasks];

        Assert.True(tasks.NeedsReview);
        Assert.DoesNotContain(tasks.Checklist, r => r.HasRequirementChange);
        Assert.Null(tasks.RequirementChangeText);
        Assert.EndsWith("an earlier phase changed, review it", tasks.StatusText);
    }
}
