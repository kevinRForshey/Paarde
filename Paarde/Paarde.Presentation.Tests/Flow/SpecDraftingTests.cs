using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/sdd-workflow T14, T16 (R4.2–R4.5): drafting and revising phase documents with the agent.
public class SpecDraftingTests : IDisposable
{
    private const string Requirements = "# R\n### R1 — List\n- **R1.1** Show.\n";

    private readonly string _root = Directory.CreateTempSubdirectory("PaardeDrafting_").FullName;
    private readonly FakeLlmRunner _llm = new() { ResultToReturn = new() { Success = true, Output = "Done." } };
    private readonly FakePromptResultStore _results = new();
    private readonly FakeRunSessionStore _sessions = new();
    private readonly FakeDialogService _dialog = new();
    private readonly PromptViewModel _prompt;
    private readonly SpecDraftRunner _runner;

    public SpecDraftingTests()
    {
        Directory.CreateDirectory(Folder);
        _prompt = new PromptViewModel(_llm, new FakeLocalSettingsService(), new FakeFolderPickerService(), new FakeFilePickerService(), _results,
            new PromptTemplateProvider(), _sessions, new FakeCodebaseIndexService(), new FakeWorkingDirectoryContext(), new FakeUiDispatcher());
        _runner = new SpecDraftRunner(_prompt, _results);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder => Path.Combine(_root, "specs", "todo");

    private string PathOf(SpecPhase phase) => SpecFolder.ForFolder(Folder).PathFor(phase)!;

    // The agent "writes" these files: each run's result gets them as proposals.
    private void AgentWrites(params (string Path, string Content)[] files) =>
        _results.OnSetResult = () =>
        {
            if (_results.Tutorial.Length > 0 && _results.Files.Count == 0)
            {
                foreach (var (path, content) in files)
                {
                    _results.Files.Add(new ProposedFileChangeViewModel(path, content));
                }
            }
        };

    private SpecWorkspaceViewModel Open(string? project = null) =>
        new(SpecFolder.ForFolder(Folder), _dialog, new FakeUiDispatcher(), new FakeSpecFolderWatcher())
        {
            Drafter = _runner,
            ProjectFolder = project ?? _root,
        };

    [Fact]
    public async Task Runner_TakesTheTargetFileRecordsASpecDraftAndClearsUp()
    {
        AgentWrites(("notes.md", "other"), ("specs/todo/requirements.md", "# Mine"));

        var result = await _runner.RunAsync("Write it", _root, PathOf(SpecPhase.Requirements));

        Assert.True(result.Succeeded);
        Assert.Equal("# Mine", result.Content);
        Assert.Contains("Write it", _llm.LastPrompt);
        Assert.Equal(RunKind.SpecDraft, _sessions.LastRecordedKind);
        Assert.Empty(_results.Files);
        Assert.Equal(string.Empty, _prompt.PromptText);
        Assert.False(_runner.IsRunning);
    }

    [Fact]
    public async Task Runner_FallsBackToTheFirstMarkdownProposal()
    {
        AgentWrites(("code.cs", "class A {}"), ("elsewhere/req.md", "# Other"));

        var result = await _runner.RunAsync("Write it", _root, PathOf(SpecPhase.Requirements));

        Assert.Equal("# Other", result.Content);
    }

    [Fact]
    public async Task Runner_NoDocument_SaysSo()
    {
        var result = await _runner.RunAsync("Write it", _root, PathOf(SpecPhase.Design));

        Assert.False(result.Succeeded);
        Assert.False(result.Cancelled);
        Assert.Equal("The agent didn't write design.md. Try again, or write it yourself.", result.Error);
    }

    [Fact]
    public async Task Runner_AFailedRunReportsTheAgentsError()
    {
        _llm.ResultToReturn = new() { Success = false, ErrorMessage = "CLI not found", ExitCode = 1 };

        var result = await _runner.RunAsync("Write it", _root, PathOf(SpecPhase.Design));

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("didn't write", result.Error);
    }

    [Fact]
    public async Task Runner_Cancel_StopsWithoutAnError()
    {
        _llm.CompleteImmediately = false;

        var run = _runner.RunAsync("Write it", _root, PathOf(SpecPhase.Design));
        Assert.True(_runner.IsRunning);
        _runner.Cancel();
        var result = await run;

        Assert.True(result.Cancelled);
        Assert.Equal("Stopped. Nothing was changed.", result.Error);
        _runner.Cancel();
    }

    [Fact]
    public async Task DraftingANewDocument_WritesItAsADraft()
    {
        AgentWrites(("specs/todo/requirements.md", Requirements));
        using var ws = Open();
        ws.Description = "A todo list";
        var req = ws[SpecPhase.Requirements];

        Assert.True(req.IsMissing);
        Assert.True(req.CanDraft);
        Assert.False(req.CanRevise);

        await req.DraftCommand.ExecuteAsync(null);

        Assert.Equal(Requirements, File.ReadAllText(PathOf(SpecPhase.Requirements)));
        Assert.Contains("A todo list", _llm.LastPrompt);
        Assert.Contains("specs/todo/requirements.md", _llm.LastPrompt);
        Assert.Equal(PhaseStatus.Draft, req.Status);
        Assert.False(req.HasProposal);
        Assert.False(ws.IsDrafting);
        Assert.True(req.CanRevise);
    }

    [Fact]
    public async Task DraftingWithNoResult_ShowsTheErrorAndTryAgainWorks()
    {
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        await req.DraftCommand.ExecuteAsync(null);

        Assert.True(req.HasDraftError);
        Assert.Contains("didn't write requirements.md", req.DraftError);

        AgentWrites(("specs/todo/requirements.md", Requirements));
        await req.TryAgainCommand.ExecuteAsync(null);

        Assert.False(req.HasDraftError);
        Assert.False(req.IsMissing);
    }

    [Fact]
    public async Task WhileDrafting_PhasesAreBusyAndCanBeStopped()
    {
        _llm.CompleteImmediately = false;
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        var draft = req.DraftCommand.ExecuteAsync(null);

        Assert.True(ws.IsDrafting);
        Assert.True(req.IsBusy);
        Assert.False(req.CanSelect);
        Assert.False(req.CanDraft);
        Assert.Equal("The agent is writing the requirements…", ws.DraftingText);
        Assert.False(await ws.DraftAsync(req, null));

        ws.CancelDraft();
        await draft;

        Assert.False(ws.IsDrafting);
        Assert.True(req.CanSelect);
        Assert.True(req.IsMissing);
    }

    [Fact]
    public async Task RevisingShowsADiff_AcceptWritesIt()
    {
        File.WriteAllText(PathOf(SpecPhase.Requirements), Requirements);
        var revised = Requirements + "- **R1.2** Add.\n";
        AgentWrites(("specs/todo/requirements.md", revised));
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        Assert.False(req.CanSendRevision);
        req.AskForChangesCommand.Execute(null);
        Assert.True(req.IsRevising);
        req.ReviseInstruction = "Add adding";
        Assert.True(req.CanSendRevision);

        await req.ReviseCommand.ExecuteAsync(null);

        Assert.False(req.IsRevising);

        Assert.Contains("Revise the requirements", _llm.LastPrompt);
        Assert.Contains("Add adding", _llm.LastPrompt);
        Assert.True(req.HasProposal);
        Assert.False(req.ShowDocument);
        Assert.False(req.CanApprove);
        Assert.Equal(string.Empty, req.ReviseInstruction);
        Assert.Contains(req.ProposalDiff, l => l.Text.Contains("R1.2") && l.Prefix.StartsWith('+'));
        Assert.Equal(Requirements, File.ReadAllText(PathOf(SpecPhase.Requirements)));

        req.AcceptProposalCommand.Execute(null);

        Assert.Equal(revised, File.ReadAllText(PathOf(SpecPhase.Requirements)));
        Assert.False(req.HasProposal);
        Assert.Empty(req.ProposalDiff);
    }

    // specs/clean-flow-ui T11 (R3.6).
    [Fact]
    public void AskForChanges_OpensTheBox_CancelClosesAndClearsIt()
    {
        File.WriteAllText(PathOf(SpecPhase.Requirements), Requirements);
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        req.AskForChangesCommand.Execute(null);
        req.ReviseInstruction = "Shorter";
        req.CancelReviseCommand.Execute(null);

        Assert.False(req.IsRevising);
        Assert.Equal(string.Empty, req.ReviseInstruction);
        Assert.Equal(Requirements, File.ReadAllText(PathOf(SpecPhase.Requirements)));

        var design = ws[SpecPhase.Design];
        design.AskForChangesCommand.Execute(null);
        Assert.False(design.IsRevising);
    }

    [Fact]
    public async Task RedraftingAnExistingDocument_DiscardKeepsIt()
    {
        File.WriteAllText(PathOf(SpecPhase.Requirements), Requirements);
        AgentWrites(("specs/todo/requirements.md", "# Something else\n"));
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];

        await req.DraftCommand.ExecuteAsync(null);
        Assert.True(req.HasProposal);

        req.DiscardProposalCommand.Execute(null);

        Assert.False(req.HasProposal);
        Assert.Equal(Requirements, File.ReadAllText(PathOf(SpecPhase.Requirements)));
        req.AcceptProposalCommand.Execute(null);
        Assert.Equal(Requirements, File.ReadAllText(PathOf(SpecPhase.Requirements)));
    }

    [Fact]
    public async Task ARevisionThatChangesNothing_SaysSo()
    {
        File.WriteAllText(PathOf(SpecPhase.Requirements), Requirements);
        AgentWrites(("specs/todo/requirements.md", Requirements.Replace("\n", "\r\n")));
        using var ws = Open();
        var req = ws[SpecPhase.Requirements];
        req.ReviseInstruction = "Nothing";

        await req.ReviseCommand.ExecuteAsync(null);

        Assert.False(req.HasProposal);
        Assert.Equal("The agent's version is the same as the current one.", req.DraftError);
        Assert.Equal("Nothing", req.ReviseInstruction);

        AgentWrites(("specs/todo/requirements.md", Requirements + "More.\n"));
        await req.TryAgainCommand.ExecuteAsync(null);

        Assert.True(req.HasProposal);
        Assert.Equal(string.Empty, req.ReviseInstruction);
    }

    [Fact]
    public async Task DesignAndTasksDraftsIncludeTheUpstreamDocuments()
    {
        File.WriteAllText(PathOf(SpecPhase.Requirements), Requirements);
        using var ws = Open();
        await ws[SpecPhase.Requirements].ApproveCommand.ExecuteAsync(null);

        AgentWrites(("specs/todo/design.md", "# D\nA list.\n"));
        await ws[SpecPhase.Design].DraftCommand.ExecuteAsync(null);

        Assert.Contains("Write the design", _llm.LastPrompt);
        Assert.Contains("**R1.1** Show.", _llm.LastPrompt);

        await ws[SpecPhase.Design].ApproveCommand.ExecuteAsync(null);
        AgentWrites(("specs/todo/tasks.md", "# Tasks\n- [ ] T1 Show _(R1.1)_\n"));
        await ws[SpecPhase.Tasks].DraftCommand.ExecuteAsync(null);

        Assert.Contains("Write the task list", _llm.LastPrompt);
        Assert.Contains("A list.", _llm.LastPrompt);
        Assert.False(ws[SpecPhase.Tasks].IsMissing);
    }

    [Fact]
    public async Task LockedPhasesAndWorkspacesWithoutAProjectCantDraft()
    {
        using var ws = Open();
        var design = ws[SpecPhase.Design];

        Assert.True(design.IsLocked);
        Assert.False(design.CanDraft);
        await design.DraftCommand.ExecuteAsync(null);
        await design.ReviseCommand.ExecuteAsync(null);
        await design.TryAgainCommand.ExecuteAsync(null);
        Assert.Equal(0, _llm.CallCount);

        using var noProject = new SpecWorkspaceViewModel(SpecFolder.ForFolder(Folder), _dialog, new FakeUiDispatcher(), new FakeSpecFolderWatcher());
        Assert.False(noProject.CanDraft);
        Assert.False(noProject[SpecPhase.Requirements].CanDraft);
        Assert.False(await noProject.DraftAsync(noProject[SpecPhase.Requirements], null));
        noProject.CancelDraft();
    }

    [Fact]
    public void History_LabelsSpecDrafts()
    {
        var at = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
        var build = new RunSession("1", at, "/p", "p", "o", "t", [], [], "Add paging");
        var draft = build with { Kind = RunKind.SpecDraft, UserPromptText = "Write the design" };

        Assert.DoesNotContain("Spec draft", HistorySessionRow.From(build).DisplayText);
        Assert.Equal($"{at.ToLocalTime():g} — Spec draft: Write the design", HistorySessionRow.From(draft).DisplayText);
    }
}
