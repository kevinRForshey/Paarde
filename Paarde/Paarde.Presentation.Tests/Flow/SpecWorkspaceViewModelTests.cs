using Paarde.Core.Specs;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/sdd-workflow T9, T11, T12: the open spec's workspace and phases, over a temp folder.
public class SpecWorkspaceViewModelTests : IDisposable
{
    private const string Requirements = "# R\n### R1 — List\n- **R1.1** Show.\n- **R1.2** Add.\n";
    private const string Design = "# D\nA list.\n";
    private const string Tasks = "# Tasks\n- [x] T1 Show _(R1.1)_\n- [ ] T2 Add _(R1.2, R9)_\n";

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 14, 3, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeWorkspace_").FullName, "todo");
    private readonly FakeDialogService _dialog = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeSpecFolderWatcher _watcher = new();

    public SpecWorkspaceViewModelTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private SpecFolder Spec => SpecFolder.ForFolder(_folder);

    private void Write(SpecPhase phase, string text) => File.WriteAllText(Spec.PathFor(phase)!, text);

    private SpecWorkspaceViewModel Open() => new(Spec, _dialog, _dispatcher, _watcher, () => Now);

    private static Task Approve(SpecPhaseViewModel phase) => phase.ApproveCommand.ExecuteAsync(null);

    // specs/clean-flow-ui T10 (R3.4).
    [Theory]
    [InlineData("# Requirements — todo\n### R1 — List\n", 1)]
    [InlineData("# Requirements\n### R1 — List\n", 1)]
    [InlineData("# Requirements — Todo list v2\n### R1 — List\n", 2)]
    [InlineData("### R1 — List\n", 1)]
    public void DisplayBlocks_LeaveOutALeadingHeadingThatOnlyNamesThePhase(string text, int shown)
    {
        Write(SpecPhase.Requirements, text);
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        Assert.Equal(shown, req.DisplayBlocks.Count);
        Assert.Equal("R1 — List", req.DisplayBlocks[^1].Spans[0].Text);
        Assert.Equal(text, File.ReadAllText(Spec.PathFor(SpecPhase.Requirements)!));
    }

    [Fact]
    public async Task ApprovingWritesSpecJsonAndUnlocksTheNextPhase()
    {
        Write(SpecPhase.Requirements, Requirements);
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        Assert.Same(req, ws.SelectedPhase);
        Assert.True(req.IsSelected);
        Assert.Equal(_folder, _watcher.WatchedFolder);
        Assert.Equal("●", req.StatusGlyph);
        Assert.Equal("Requirements, draft", req.AccessibleName);
        Assert.Equal("Draft – not approved yet", req.StatusText);
        Assert.Equal("Draft", req.StatusChipText);
        Assert.Equal(StatusChipKind.Neutral, req.StatusChipKind);
        Assert.True(req.CanApprove);
        Assert.False(req.CanUnapprove);
        Assert.True(ws[SpecPhase.Design].IsLocked);
        Assert.Equal("🔒", ws[SpecPhase.Design].StatusGlyph);
        Assert.Equal("Design, locked", ws[SpecPhase.Design].AccessibleName);
        Assert.NotEmpty(req.DocumentBlocks);

        await Approve(req);

        var status = SpecStatusFile.Read(_folder);
        Assert.Equal(SpecKind.Full, status.Kind);
        Assert.Equal(Now, status.GetApproval(SpecPhase.Requirements)?.ApprovedAt);
        Assert.Equal(PhaseStatus.Approved, req.Status);
        Assert.Equal("✓", req.StatusGlyph);
        Assert.Equal("Requirements, approved", req.AccessibleName);
        Assert.StartsWith("Approved ", req.StatusText);
        Assert.Equal("Approved " + Now.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture), req.StatusChipText);
        Assert.Equal(StatusChipKind.Success, req.StatusChipKind);
        Assert.Equal("Not written", ws[SpecPhase.Design].StatusChipText);
        Assert.False(ws[SpecPhase.Design].IsLocked);
        Assert.True(ws[SpecPhase.Design].IsMissing);
        Assert.Equal("○", ws[SpecPhase.Design].StatusGlyph);
        Assert.Equal("Not written yet", ws[SpecPhase.Design].StatusText);
        Assert.False(await ws.ApproveAsync(SpecPhase.Requirements));
    }

    [Fact]
    public async Task UnapproveReturnsToDraftWithoutTouchingTheDocument()
    {
        Write(SpecPhase.Requirements, Requirements);
        using var ws = Open();
        await Approve(ws[SpecPhase.Requirements]);

        ws[SpecPhase.Requirements].UnapproveCommand.Execute(null);

        Assert.Equal(PhaseStatus.Draft, ws[SpecPhase.Requirements].Status);
        Assert.Equal(Requirements, File.ReadAllText(Spec.RequirementsPath));
        Assert.Null(SpecStatusFile.Read(_folder).GetApproval(SpecPhase.Requirements));
        ws.Unapprove(SpecPhase.Design);
    }

    [Fact]
    public async Task ApprovingBelowAChangedPhaseAsksFirst()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Design, Design);
        using var ws = Open();
        await Approve(ws[SpecPhase.Requirements]);
        await Approve(ws[SpecPhase.Design]);
        Write(SpecPhase.Design, Design + "More.\n");
        Write(SpecPhase.Tasks, "# Tasks\n- [ ] T1 _(R1)_\n");
        Write(SpecPhase.Requirements, Requirements + "- **R1.3** Remove.\n");
        ws.Reload();

        Assert.Equal("!", ws[SpecPhase.Design].StatusGlyph);
        Assert.EndsWith("changed since", ws[SpecPhase.Design].StatusText);
        Assert.Equal("Design, changed since approval", ws[SpecPhase.Design].AccessibleName);
        Assert.Equal("Changed since approval", ws[SpecPhase.Design].StatusChipText);
        Assert.Equal(StatusChipKind.Caution, ws[SpecPhase.Design].StatusChipKind);

        _dialog.ConfirmResultToReturn = false;
        Assert.False(await ws.ApproveAsync(SpecPhase.Tasks));
        Assert.Equal("Requirements and Design have changed since you approved them. Approve tasks anyway?", _dialog.LastConfirmMessage);

        _dialog.ConfirmResultToReturn = true;
        Assert.True(await ws.ApproveAsync(SpecPhase.Design));
        Assert.Equal("Requirements has changed since you approved it. Approve design anyway?", _dialog.LastConfirmMessage);
    }

    [Fact]
    public async Task ReapprovingAnUpstreamPhaseAsksForReviewDownstream()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Design, Design);
        var clock = Now;
        using var ws = new SpecWorkspaceViewModel(Spec, _dialog, _dispatcher, null, () => clock = clock.AddMinutes(1));
        await ws.ApproveAsync(SpecPhase.Requirements);
        await ws.ApproveAsync(SpecPhase.Design);
        ws.Unapprove(SpecPhase.Requirements);
        await ws.ApproveAsync(SpecPhase.Requirements);
        var design = ws[SpecPhase.Design];

        Assert.True(design.NeedsReview);
        Assert.Equal("!", design.StatusGlyph);
        Assert.Contains("review it", design.StatusText);
        Assert.Equal("Design, approved, needs review", design.AccessibleName);
        Assert.True(design.CanApprove);

        await Approve(design);

        Assert.False(design.NeedsReview);
    }

    [Fact]
    public async Task TasksShowReferencesAndCoverage()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Tasks, Tasks);
        using var ws = Open();
        var tasks = ws[SpecPhase.Tasks];

        Assert.True(tasks.IsTasks);
        Assert.False(tasks.IsDocumentPhase);
        Assert.Equal("1 of 2 done", tasks.ProgressText);
        var t2 = tasks.Checklist.Single(r => r.Title.StartsWith("T2"));
        Assert.Equal(["R1.2", "R9"], t2.References);
        Assert.True(t2.HasReferences);
        Assert.Equal("R1.2 R9", t2.ReferencesText);
        Assert.True(tasks.HasCoverageGaps);
        Assert.Equal("Tasks cover 2 of 2 requirements.", tasks.CoverageText);
        Assert.Equal("Tasks refer to requirements that don't exist: R9.", tasks.CoverageDetails);
        Assert.Empty(tasks.UncoveredRequirements);
        Assert.Equal(["R9 (in “T2 Add _(R1.2, R9)_”)"], tasks.UnknownReferences);

        ws.HighlightOpenTasks = true;

        Assert.True(tasks.Checklist.Single(r => r.Title.StartsWith("T2")).IsHighlighted);
        Assert.True(await ws.ApproveAsync(SpecPhase.Tasks) is false);
    }

    // specs/ease-of-use R9.7: no tasks yet, so no "0 of N covered" in the way.
    [Fact]
    public void TaskListWithoutTasksShowsNoCoverage()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Tasks, "Just a note, no tasks yet.\n");
        using var ws = Open();

        Assert.Null(ws[SpecPhase.Tasks].CoverageText);
        Assert.Null(ws[SpecPhase.Tasks].CoverageDetails);
        Assert.False(ws[SpecPhase.Tasks].HasCoverageGaps);
    }

    [Fact]
    public void TasksWithoutRequirementsHaveNoCoverage()
    {
        Write(SpecPhase.Tasks, "# T\n- [ ] One\n");
        using var ws = Open();

        Assert.Equal(SpecKind.Quick, ws.Kind);
        Assert.Null(ws[SpecPhase.Tasks].CoverageText);
        Assert.False(ws[SpecPhase.Tasks].HasCoverageGaps);
        Assert.Equal("–", ws[SpecPhase.Requirements].StatusGlyph);
        Assert.Equal("Skipped (quick spec)", ws[SpecPhase.Requirements].StatusText);
        Assert.Equal("Requirements, skipped", ws[SpecPhase.Requirements].AccessibleName);
        Assert.Equal([SpecPhase.Tasks], ws.VisiblePhases.Select(p => p.Phase));
        Assert.True(ws[SpecPhase.Tasks].CanConvertToFull);
    }

    [Fact]
    public async Task QuickSpecsConvertToFull()
    {
        Write(SpecPhase.Tasks, "# T\n- [ ] One\n");
        using var ws = Open();
        await Approve(ws[SpecPhase.Tasks]);
        Assert.Equal(SpecKind.Quick, SpecStatusFile.Read(_folder).Kind);

        ws[SpecPhase.Tasks].ConvertToFullCommand.Execute(null);

        Assert.Equal(SpecKind.Full, ws.Kind);
        Assert.Equal(SpecKind.Full, SpecStatusFile.Read(_folder).Kind);
        Assert.Equal(SpecPhase.Requirements, ws.SelectedPhase.Phase);
        Assert.True(ws[SpecPhase.Tasks].IsLocked);

        ws.ConvertToFull();
    }

    [Fact]
    public void EditSaveAndCancel()
    {
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];
        var changes = 0;
        ws.Changed += (_, _) => changes++;

        Assert.True(req.IsMissing);
        Assert.False(req.ShowDocument);
        Assert.False(req.CanEdit);

        req.WriteFromTemplateCommand.Execute(null);

        Assert.True(File.Exists(Spec.RequirementsPath));
        Assert.True(req.IsEditing);
        Assert.Contains("Requirements — todo", req.EditText);
        Assert.False(req.CanApprove);

        req.EditText = "# Mine\n";
        req.SaveEditCommand.Execute(null);

        Assert.False(req.IsEditing);
        Assert.True(req.ShowDocument);
        Assert.Equal("# Mine\n", File.ReadAllText(Spec.RequirementsPath));
        Assert.Equal("# Mine\n", req.DocumentText);

        req.EditCommand.Execute(null);
        req.EditText = "thrown away";
        req.CancelEditCommand.Execute(null);

        Assert.Equal("# Mine\n", File.ReadAllText(Spec.RequirementsPath));
        Assert.True(changes >= 4);

        // specs/ease-of-use R9.6: a locked phase can still be written by hand.
        var design = ws[SpecPhase.Design];
        Assert.True(design.IsLocked);
        design.EditCommand.Execute(null);
        Assert.False(design.IsEditing);
        design.WriteFromTemplateCommand.Execute(null);
        Assert.True(File.Exists(Spec.DesignPath));
        Assert.True(design.IsEditing);
    }

    // specs/ease-of-use T24a (R9.6): the task list is edited in place as Markdown, even while it's
    // locked behind unapproved requirements and design; drafting and approving stay locked.
    [Fact]
    public void LockedTasks_CanBeEditedByHand()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Design, Design);
        Write(SpecPhase.Tasks, Tasks);
        using var ws = Open();
        var tasks = ws[SpecPhase.Tasks];

        Assert.True(tasks.IsLocked);
        Assert.False(tasks.CanApprove);
        Assert.True(tasks.CanEdit);

        tasks.EditCommand.Execute(null);
        Assert.True(tasks.IsEditing);
        Assert.Equal(Tasks, tasks.EditText);

        tasks.EditText = Tasks + "- [ ] T3 Remove _(R1.2)_\n";
        tasks.SaveEditCommand.Execute(null);

        Assert.False(tasks.IsEditing);
        Assert.Contains("T3 Remove", File.ReadAllText(Spec.TasksPath));
        Assert.Contains(tasks.Checklist, r => r.Title.Contains("Remove"));
        Assert.True(tasks.IsLocked);
    }

    // R9.6: the ⋯ menu's "Open in task editor" is only on the Tasks phase.
    [Fact]
    public void OpenTaskEditor_IsOnlyOnTheTasksPhase()
    {
        var command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
        using var ws = new SpecWorkspaceViewModel(Spec, _dialog, _dispatcher, _watcher, () => Now) { OpenTaskEditor = command };

        Assert.Same(command, ws[SpecPhase.Tasks].OpenTaskEditorCommand);
        Assert.Null(ws[SpecPhase.Requirements].OpenTaskEditorCommand);
    }

    [Fact]
    public void ASaveThatFailsSaysSo()
    {
        Write(SpecPhase.Requirements, Requirements);
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];
        req.EditCommand.Execute(null);
        Directory.Delete(_folder, recursive: true);
        File.WriteAllText(_folder, "a file where the folder was");

        req.SaveEditCommand.Execute(null);

        Assert.True(req.IsEditing);
        Assert.StartsWith("Couldn't save requirements.md", req.SaveError);
        File.Delete(_folder);
        Directory.CreateDirectory(_folder);
    }

    [Fact]
    public void FolderChangesReloadOnTheUiThread()
    {
        using var ws = Open();
        Write(SpecPhase.Requirements, Requirements);

        _watcher.RaiseChanged();

        Assert.True(ws[SpecPhase.Requirements].IsMissing);
        _dispatcher.RunPending();
        Assert.Equal(PhaseStatus.Draft, ws[SpecPhase.Requirements].Status);

        ws.Dispose();
        Assert.True(_watcher.IsDisposed);
    }

    [Fact]
    public async Task ASingleDocumentIsNeverApproved()
    {
        var path = Path.Combine(_folder, "ROADMAP.md");
        File.WriteAllText(path, "# Roadmap\n- [ ] Ship\n");
        using var ws = new SpecWorkspaceViewModel(SpecFolder.ForDocument("ROADMAP.md", path), _dialog, _dispatcher, _watcher);
        var tasks = ws[SpecPhase.Tasks];

        Assert.Equal("Task list", tasks.StatusText);
        Assert.False(tasks.CanApprove);
        Assert.Null(_watcher.WatchedFolder);
        Assert.False(await ws.ApproveAsync(SpecPhase.Tasks));
        ws.Unapprove(SpecPhase.Tasks);
        ws.ConvertToFull();
        Assert.Equal(SpecKind.SingleDocument, ws.Kind);

        tasks.EditCommand.Execute(null);
        tasks.SaveEditCommand.Execute(null);
        Assert.Null(tasks.SaveError);
        Assert.Equal("This document has no separate phases.", ws.WritePhase(SpecPhase.Design, "x"));
    }

    [Fact]
    public void PhaseTitlesAndPurposes()
    {
        Assert.Equal("Design", SpecPhaseViewModel.PhaseTitle(SpecPhase.Design));
        Assert.All(Enum.GetValues<SpecPhase>(), p => Assert.False(string.IsNullOrWhiteSpace(FlowGuidance.PhasePurpose(p))));
    }

    [Fact]
    public void PickerSummaries()
    {
        Write(SpecPhase.Requirements, Requirements);
        var gate = SpecGate.Evaluate(Spec, SpecStatusFile.Read(_folder));

        Assert.Equal("Requirements ● · Design ○ · Tasks ○", SpecPickerOption.Summarize(gate));

        var option = new SpecPickerOption(Spec, gate);
        Assert.Equal("todo", option.ToString());
        Assert.Equal(_folder, option.FullPath);

        var empty = SpecGate.Evaluate(SpecFolder.ForDocument("x.md", "x.md"), new SpecStatus(), _ => "# none\n");
        Assert.Equal("No tasks", SpecPickerOption.Summarize(empty));
    }

    // specs/spec-closed-loop T9 (R3.1).
    [Fact]
    public async Task ApprovingRequirementsRecordsEachRequirementsHashAndText()
    {
        Write(SpecPhase.Requirements, Requirements);
        using var ws = Open();

        await Approve(ws[SpecPhase.Requirements]);

        var status = SpecStatusFile.Read(_folder);
        Assert.Equal(["R1", "R1.1", "R1.2"], status.RequirementHashes!.Keys.Order());
        Assert.Equal(SpecContentHash.Compute("Show."), status.RequirementHashes["R1.1"]);
        Assert.Equal("Add.", status.RequirementTexts!["R1.2"]);

        ws.Unapprove(SpecPhase.Requirements);
        Assert.NotNull(SpecStatusFile.Read(_folder).RequirementHashes);
    }

    [Fact]
    public async Task ApprovingOtherPhasesRecordsNoRequirementHashes()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Design, Design);
        File.WriteAllText(SpecStatusFile.PathIn(_folder),
            $$"""{ "version": 1, "kind": "full", "phases": { "requirements": { "approvedAt": "2026-12-08T14:03:00+00:00", "sha256": "{{SpecContentHash.ComputeFor(SpecPhase.Requirements, Requirements)}}" } } }""");
        using var ws = Open();

        Assert.True(await ws.ApproveAsync(SpecPhase.Design));

        Assert.Null(SpecStatusFile.Read(_folder).RequirementHashes);
    }

    // specs/spec-closed-loop T26 (R4.7, R4.9): Done ✓ in the picker, the rail and the banner, then
    // Reopened once the requirements change.
    [Fact]
    public void AClosedSpecShowsDoneAndAChangedOneShowsReopened()
    {
        Write(SpecPhase.Requirements, Requirements);
        Write(SpecPhase.Tasks, Tasks);
        using var ws = Open();
        Assert.False(ws.IsClosedBannerShown);
        Assert.Null(ws.ClosureBannerTitle);
        var openSummary = SpecPickerOption.Summarize(ws.Gate);
        var changed = 0;
        ws.PropertyChanged += (_, e) => changed += e.PropertyName == nameof(SpecWorkspaceViewModel.IsClosedBannerShown) ? 1 : 0;

        var record = new VerificationRecord("todo", Now, SpecVerdict.Done,
            [new VerificationItem("R1.1", "Show.", EvidenceKind.SignedOff, null, [])], new Dictionary<string, string>(), null, null);
        SpecCloseService.Close(ws.Spec, ws.Status, record);
        ws.Reload();

        Assert.True(ws.IsClosedBannerShown);
        Assert.False(ws.IsReopenedBannerShown);
        Assert.Equal("Done ✓", ws.ClosureBannerTitle);
        Assert.Contains("verification.md", ws.ClosureBannerText);
        Assert.Equal("Done ✓", SpecPickerOption.Summarize(ws.Gate));
        Assert.Equal("Done ✓", FlowGuidance.SpecRailText(ws));
        Assert.Equal(1, changed);

        Write(SpecPhase.Requirements, Requirements.Replace("Add.", "Add and edit."));
        ws.Reload();

        Assert.False(ws.IsClosedBannerShown);
        Assert.True(ws.IsReopenedBannerShown);
        Assert.Equal("Reopened", ws.ClosureBannerTitle);
        Assert.StartsWith("Requirements changed since verification.", ws.ClosureBannerText);
        Assert.StartsWith("Reopened · ", SpecPickerOption.Summarize(ws.Gate));
        Assert.StartsWith("Reopened · ", FlowGuidance.SpecRailText(ws));
        Assert.NotEqual(openSummary, SpecPickerOption.Summarize(ws.Gate));
    }

    [Theory]
    [InlineData(SpecClosure.Open, null)]
    [InlineData(SpecClosure.Done, "Done ✓")]
    [InlineData(SpecClosure.DoneWithExceptions, "Done with exceptions")]
    [InlineData(SpecClosure.Reopened, "Reopened")]
    public void ClosureLabels(SpecClosure closure, string? label) => Assert.Equal(label, FlowGuidance.ClosureLabel(closure));
}
