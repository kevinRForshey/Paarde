using Microsoft.Extensions.Time.Testing;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/spec-closed-loop T28: the acceptance criteria, one scenario each, over a temp project. The
// lint, trace store, mention scan, impact approval, verify and close are the real ones; only the
// dialogs and the agent are faked. The UI half of each (the panels, the dialog, the card) is in the
// render walk (FlowPagesRenderTests).
public sealed class SpecClosedLoopAcceptanceTests : IDisposable
{
    private const string Requirements = """
        # Requirements — todo

        ### R1 — Add

        - **R1.1** Users can add a todo.
        - **R1.2** Adding an empty todo is rejected.
        - **R1.3** Users can mark a todo done.

        ### R2 — List

        - **R2.1** Users can list their todos.

        ## Acceptance criteria

        - **AC-1** An added todo shows in the list.

        """;

    private const string Tasks = """
        # Tasks

        - [x] T1 Add command _(R1.1)_
        - [x] T2 Reject empty input _(R1.2)_
        - [x] T3 Done command _(R1.3)_
        - [x] T4 List command _(R2.1, AC-1)_

        """;

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("PaardeAcceptance_").FullName;
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly ImpactDialog _impact = new();
    private readonly PromptResultStore _results = new();
    private readonly TraceStore _traceStore;
    private readonly IdMentionIndex _index = new(new FakeGitService());
    private readonly TraceViewModel _trace;
    private readonly List<SpecWorkspaceViewModel> _opened = [];

    public SpecClosedLoopAcceptanceTests()
    {
        Directory.CreateDirectory(Folder);
        _traceStore = new TraceStore(_results, new FakeTimeProvider(Now));
        _trace = new TraceViewModel(_index, _traceStore, _dispatcher);
    }

    public void Dispose()
    {
        _opened.ForEach(w => w.Dispose());
        Directory.Delete(_root, recursive: true);
    }

    private string Folder => Path.Combine(_root, "specs", "todo");

    private SpecFolder Spec => SpecFolder.ForFolder(Folder);

    private void Write(string relativePath, string text)
    {
        var full = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private void WriteSpec(string requirements, string tasks = Tasks)
    {
        File.WriteAllText(Spec.PathFor(SpecPhase.Requirements)!, requirements);
        File.WriteAllText(Spec.PathFor(SpecPhase.Tasks)!, tasks);
    }

    // The workspace as the Spec step builds it, reopening tasks the way SpecTodoViewModel does.
    private SpecWorkspaceViewModel Open(SpecFolder? spec = null)
    {
        var ws = new SpecWorkspaceViewModel(spec ?? Spec, _dialogs, _dispatcher, new FakeSpecFolderWatcher(), () => Now)
        {
            ProjectFolder = _root,
            ImpactDialog = _impact,
            ReopenTasks = notes => Task.FromResult(ReopenTasks(notes)),
        };
        _opened.Add(ws);
        return ws;
    }

    private int ReopenTasks(IReadOnlyDictionary<string, string> notes)
    {
        var path = Spec.PathFor(SpecPhase.Tasks)!;
        var editor = new SpecEditor(SpecParser.Parse(File.ReadAllText(path)));
        var assigner = TaskIdAssigner.Assign(editor.Document);
        var reopened = 0;
        foreach (var (id, note) in notes)
        {
            if (assigner.Find(id) is { Checked: true } item && editor.SetChecked(item, false))
            {
                editor.AddNote(item, note);
                reopened++;
            }
        }

        File.WriteAllText(path, SpecSerializer.Serialize(editor.Document));
        return reopened;
    }

    private async Task AttachTraceAsync(SpecWorkspaceViewModel ws)
    {
        _trace.Attach(ws, _root);
        await WaitForScanAsync();
    }

    private async Task WaitForScanAsync()
    {
        for (var i = 0; i < 200 && (_index.IsScanning || _trace.IsScanning); i++)
        {
            await Task.Delay(10);
            _dispatcher.RunPending();
        }

        _dispatcher.RunPending();
    }

    private static string Findings(SpecLintViewModel lint) =>
        string.Join(", ", lint.Findings.Select(f => $"{f.SeverityText} {f.RuleId}"));

    [Fact]
    public async Task AC1_ADuplicateIdIsAnErrorAVagueWordAWarningAndApprovingAsks()
    {
        WriteSpec("""
            # Requirements — todo

            ### R1 — Add

            - **R1.1** Users can add a todo.

            ### R2 — List

            - **R2.1** Users can list their todos.

            ### R2 — Speed

            - **R3.1** The list should be fast.

            ## Acceptance criteria

            - **AC-1** An added todo shows in the list.

            """);
        var ws = Open();
        var phase = ws[SpecPhase.Requirements];

        Assert.Equal("Error R1.3.1, Warning R1.3.3", Findings(phase.Lint));
        var lines = new List<int>();
        phase.GoToLineRequested += (_, line) => lines.Add(line);
        phase.Lint.GoToCommand.Execute(phase.Lint.Findings.Single(f => f.IsError));
        Assert.Equal([11], lines);

        _dialogs.ConfirmResultToReturn = false;
        await phase.ApproveCommand.ExecuteAsync(null);
        Assert.Equal("Approve requirements with errors?", _dialogs.LastConfirmTitle);
    }

    [Fact]
    public void AC2_AnIgnoreCommentDropsTheWarningAndIsCounted()
    {
        WriteSpec(Requirements.Replace(
            "- **R1.3** Users can mark a todo done.",
            "<!-- paarde-ignore: R1.3.3 -->\n- **R1.3** Marking a todo done should be fast."));
        var ws = Open();
        var lint = ws[SpecPhase.Requirements].Lint;

        Assert.Empty(lint.Findings);
        Assert.Equal("No problems found · 1 ignored", lint.Summary);
    }

    [Fact]
    public async Task AC3_AnUndefinedIdIsAnErrorAndAnUnplannedRequirementShowsUnderNoTasks()
    {
        WriteSpec(Requirements, Tasks.Replace("- [x] T3 Done command _(R1.3)_", "- [x] T3 Done command _(R9)_"));
        var ws = Open();
        await AttachTraceAsync(ws);

        Assert.Contains("Error R1.4.1", Findings(ws[SpecPhase.Tasks].Lint));
        Assert.Contains("Warning R1.4.4", Findings(ws[SpecPhase.Tasks].Lint));
        _trace.Filters.Single(f => f.Filter == TraceFilter.NoTasks).IsSelected = true;
        Assert.Equal(["R1.3"], _trace.Rows.Select(r => r.Id));
    }

    [Fact]
    public async Task AC4_AnApplyForATaskIsTracedAndUndoTakesItBack()
    {
        WriteSpec(Requirements);
        var ws = Open();
        await AttachTraceAsync(ws);
        _results.SetResult("t", [], _root, target: new BuildTarget(Folder, ["T2"]));

        _traceStore.RecordApply([new TracedFile("src/AddCommand.cs", "", "a\n"), new TracedFile("src/TodoInput.cs", "x\n", "y\n")]);
        _dispatcher.RunPending();

        Assert.Equal(["T2 src/AddCommand.cs", "T2 src/TodoInput.cs"], TraceFile.Read(Folder).Select(e => $"{e.TaskId} {e.Path}"));
        Assert.Equal("2 files", _trace.Rows.Single(r => r.Id == "R1.2").FilesText);

        _traceStore.RemoveLastApply();
        _dispatcher.RunPending();

        Assert.Empty(TraceFile.Read(Folder));
        Assert.Equal("0 files", _trace.Rows.Single(r => r.Id == "R1.2").FilesText);
    }

    [Fact]
    public async Task AC5_ATestNamedForARequirementCountsAndALongerIdDoesNot()
    {
        WriteSpec(Requirements);
        Write("Todo.Tests/AddTests.cs", "class AddTests { void R1_2_RejectsEmptyInput() { } }\n");
        Write("src/Codes.cs", "const string Code = \"R10\";\n");
        var ws = Open();

        await AttachTraceAsync(ws);

        Assert.Equal("1 test", _trace.Rows.Single(r => r.Id == "R1.2").TestsText);
        Assert.DoesNotContain(_trace.Mentions, m => m.Path == "src/Codes.cs");
    }

    [Fact]
    public async Task AC6_ChangingARequirementReopensOnlyItsTask()
    {
        WriteSpec(Requirements);
        Assert.True(await Open().ApproveAsync(SpecPhase.Requirements));
        WriteSpec(Requirements.Replace("Adding an empty todo is rejected.", "Adding an empty or blank todo is rejected."));
        var ws = Open();
        _impact.Outcome = ChangeImpactOutcome.ReopenAndApprove;

        Assert.True(await ws.ApproveAsync(SpecPhase.Requirements));

        var impact = _impact.Shown!;
        var change = Assert.Single(impact.Changes);
        Assert.Equal(("R1.2", "Adding an empty todo is rejected.", "Adding an empty or blank todo is rejected."), (change.Id, change.OldText, change.NewText));
        Assert.Equal(["T2"], impact.Tasks.Select(t => t.Id));
        Assert.Equal("Reopen 1 task and approve", impact.ReopenButtonText);
        // On Windows the raw-string fixtures check out with CRLF, and the editor keeps the file's endings.
        var tasks = File.ReadAllText(Spec.PathFor(SpecPhase.Tasks)!).ReplaceLineEndings("\n");
        Assert.Contains("- [ ] T2 Reject empty input _(R1.2)_\n  _2026-12-18: Reopened", tasks);
        Assert.Contains("- [x] T3 Done command _(R1.3)_", tasks);
    }

    [Fact]
    public async Task AC7_WithEverythingTestedCloseWritesTheRecordAndShowsDone()
    {
        WriteSpec(Requirements);
        Write("Todo.Tests/TodoTests.cs", """
            class TodoTests
            {
                void R1_1_Adds() { }
                void R1_2_RejectsEmptyInput() { }
                void R1_3_MarksDone() { }
                void R2_1_Lists() { } // AC-1
            }
            """);
        var ws = Open();
        await AttachTraceAsync(ws);
        var verify = new VerifySpecViewModel(_trace, new VerifySpecViewModelTests.FakeVerifyAgent(), null, new FakeTimeProvider(Now))
        {
            CheckRun = new CheckRunSummary(Now, true, 5, 5),
        };

        Assert.Equal(["R1.1", "R1.2", "R1.3", "R2.1", "AC-1"], verify.Items.Select(i => i.Id));
        Assert.All(verify.Items, i => Assert.Equal(EvidenceKind.Tested, i.Evidence));
        Assert.Null(verify.OpenTasksWarning);

        verify.CloseCommand.Execute(null);

        Assert.True(File.Exists(Path.Combine(Folder, VerificationMarkdown.FileName)));
        Assert.Equal(SpecClosure.Done, ws.Gate.Closure);
        Assert.Equal("Done ✓", SpecPickerOption.Summarize(ws.Gate));
        Assert.Equal("Done ✓", FlowGuidance.SpecRailText(ws));
    }

    [Fact]
    public async Task AC8_AnItemWithNoEvidenceBlocksCloseUntilSignedOff()
    {
        WriteSpec(Requirements);
        Write("Todo.Tests/TodoTests.cs", "class T { void R1_1_A() { } void R1_2_B() { } void R1_3_C() { } void R2_1_D() { } }\n");
        var ws = Open();
        await AttachTraceAsync(ws);
        var verify = new VerifySpecViewModel(_trace, new VerifySpecViewModelTests.FakeVerifyAgent(), null, new FakeTimeProvider(Now))
        {
            CheckRun = new CheckRunSummary(Now, true, 4, 4),
        };
        var ac = verify.Items.Single(i => i.Id == "AC-1");
        Assert.Equal(EvidenceKind.None, ac.Evidence);

        Assert.False(verify.CloseCommand.CanExecute(null));
        Assert.Equal("AC-1 isn't verified yet.", verify.CloseBlockedReason);

        ac.NoteDraft = "Checked by hand in the CLI.";
        ac.SignOffCommand.Execute(null);

        Assert.True(verify.CloseCommand.CanExecute(null));
        Assert.Equal("Checked by hand in the CLI.", verify.Items.Single(i => i.Id == "AC-1").Detail);
    }

    [Fact]
    public void AC9_EditingARequirementAfterClosingReopensTheSpec()
    {
        WriteSpec(Requirements);
        var ws = Open();
        var record = new VerificationRecord("todo", Now, SpecVerdict.Done,
            [new VerificationItem("R1.1", "Users can add a todo.", EvidenceKind.SignedOff, null, [])], new Dictionary<string, string>(), null, null);
        SpecCloseService.Close(ws.Spec, ws.Status, record);
        ws.Reload();
        Assert.Equal("Done ✓", SpecPickerOption.Summarize(ws.Gate));

        WriteSpec(Requirements.Replace("Users can list their todos.", "Users can list and filter their todos."));
        ws.Reload();

        Assert.True(ws.IsReopenedBannerShown);
        Assert.DoesNotContain("Done", SpecPickerOption.Summarize(ws.Gate));
    }

    [Fact]
    public async Task AC10_AQuickSpecChecksOnlyPlaceholdersAndClosesBySignOff()
    {
        WriteSpec("# Todo\n\nUsers can add todos and list them. Sorting is TBD.\n", "- [x] Build it\n");
        var ws = Open();
        await AttachTraceAsync(ws);

        Assert.Equal("Warning R1.3.5", Findings(ws[SpecPhase.Requirements].Lint));
        Assert.Equal(TraceViewModel.NoIdsText, _trace.EmptyText);

        var verify = new VerifySpecViewModel(_trace, new VerifySpecViewModelTests.FakeVerifyAgent(), null, new FakeTimeProvider(Now));
        var item = Assert.Single(verify.Items);
        Assert.Equal(VerificationPlan.SpecItemId, item.Id);
        item.SignOffCommand.Execute(null);
        verify.CloseCommand.Execute(null);

        Assert.Equal(SpecClosure.Done, ws.Gate.Closure);
    }

    private sealed class ImpactDialog : IChangeImpactDialog
    {
        public ChangeImpactOutcome Outcome { get; set; } = ChangeImpactOutcome.ApproveOnly;

        public ChangeImpactViewModel? Shown { get; private set; }

        public Task<ChangeImpactOutcome> ShowAsync(ChangeImpactViewModel impact)
        {
            Shown = impact;
            return Task.FromResult(Outcome);
        }
    }
}
