using Microsoft.Extensions.Time.Testing;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/spec-closed-loop T25 (R4.1, R4.4–R4.7, R4.10).
public sealed class VerifySpecViewModelTests : IDisposable
{
    private const string Requirements = "# Requirements\n- **R1** Sign in.\n  - **R1.1** Password.\n- **R2** Sign out.\n";
    private const string Tasks = "# Tasks\n- [x] T1 Form _(R1.1)_\n- [ ] T2 Button _(R2)_\n- [ ] T3 Menu _(R2)_\n";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("paarde-verify-").FullName;
    private readonly TraceViewModelTests.FakeMentionIndex _index = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeVerifyAgent _agent = new();
    private readonly TraceViewModel _trace;
    private readonly NotesDialog _dialog = new();
    private readonly VerifySpecViewModel _verify;
    private SpecWorkspaceViewModel? _workspace;

    public VerifySpecViewModelTests()
    {
        Directory.CreateDirectory(SpecFolderPath);
        _trace = new TraceViewModel(_index, new TraceViewModelTests.FakeTraceStore(), _dispatcher);
        _verify = new VerifySpecViewModel(_trace, _agent, _dialog, new FakeTimeProvider(Now));
    }

    public void Dispose()
    {
        _workspace?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string SpecFolderPath => Path.Combine(_root, "specs", "login");

    private SpecFolder Spec => SpecFolder.ForFolder(SpecFolderPath);

    private SpecWorkspaceViewModel Open(string requirements = Requirements, string tasks = Tasks)
    {
        File.WriteAllText(Spec.PathFor(SpecPhase.Requirements)!, requirements);
        File.WriteAllText(Spec.PathFor(SpecPhase.Tasks)!, tasks);
        _workspace = new SpecWorkspaceViewModel(Spec, new FakeDialogService(), _dispatcher);
        _trace.Attach(_workspace, _root);
        return _workspace;
    }

    private VerifyItemViewModel Item(string id) => _verify.Items.Single(i => i.Id == id);

    [Fact]
    public void ListsTheLeavesWithNoEvidenceAndWarnsAboutOpenTasks()
    {
        Assert.False(_verify.IsAvailable);

        Open();

        Assert.True(_verify.IsAvailable);
        Assert.Equal(["R1.1", "R2"], _verify.Items.Select(i => i.Id));
        Assert.All(_verify.Items, i => Assert.Equal("No evidence", i.EvidenceText));
        Assert.Equal("2 tasks still open", _verify.OpenTasksWarning);
        Assert.False(_verify.CanClose);
        Assert.Equal("2 items aren't verified yet: R1.1, R2.", _verify.CloseBlockedReason);
        Assert.False(_verify.CloseCommand.CanExecute(null));
        Assert.True(_verify.CloseWithExceptionsCommand.CanExecute(null));
        Assert.Contains("haven't run yet", _verify.CheckRunText);
    }

    [Fact]
    public void APassingCheckRunAfterATestMentionMakesAnItemTested()
    {
        Open();
        _index.Complete([new IdMention("R1.1", "tests/LoginTests.cs", 4, true)]);
        _dispatcher.RunPending();

        _verify.CheckRun = new CheckRunSummary(Now, true, 3, 3);

        Assert.Equal(EvidenceKind.Tested, Item("R1.1").Evidence);
        Assert.Equal(EvidenceKind.None, Item("R2").Evidence);
        Assert.Contains("3 of 3 passed", _verify.CheckRunText);
    }

    [Fact]
    public async Task AskingTheAgentSendsTheUntestedItemsAndAppliesItsVerdicts()
    {
        Open();
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllText(Path.Combine(_root, "src", "Logout.cs"), "class Logout {} // R2\n");
        _index.Complete([new IdMention("R2", "src/Logout.cs", 1, false), new IdMention("R1.1", "../outside.cs", 1, false)]);
        _dispatcher.RunPending();
        _agent.Output = """{"items":[{"id":"R1.1","verdict":"met","reason":"Form posts it.","references":["src/Form.cs:3"]},{"id":"R2","verdict":"not_met","reason":"No button.","references":[]}]}""";

        await _verify.AskAgentCommand.ExecuteAsync(null);

        Assert.Contains("- R1.1: Password.", _agent.Prompt);
        Assert.Contains("### File: src/Logout.cs", _agent.Prompt);
        Assert.DoesNotContain("outside.cs\n```", _agent.Prompt);
        Assert.Equal((_root, "Verify login"), (_agent.WorkingDirectory, _agent.Title));
        Assert.Equal(EvidenceKind.AgentMet, Item("R1.1").Evidence);
        Assert.Equal(["src/Form.cs:3"], Item("R1.1").References);
        Assert.Equal(EvidenceKind.AgentNotMet, Item("R2").Evidence);
        Assert.Equal("The agent judged 2 of 2 items.", _verify.AgentStatus);
        Assert.False(_verify.IsAsking);
    }

    [Theory]
    [InlineData("no json here", null, "The agent's answer had no JSON in it.")]
    [InlineData("", "The CLI isn't signed in.", "The CLI isn't signed in.")]
    public async Task AFailedRunLeavesTheStatusesAndOffersTryAgain(string output, string? error, string shown)
    {
        Open();
        _agent.Output = """{"items":[{"id":"R2","verdict":"met","reason":"Ok.","references":[]}]}""";
        await _verify.AskAgentCommand.ExecuteAsync(null);
        (_agent.Output, _agent.Error) = (output, error);

        await _verify.AskAgentCommand.ExecuteAsync(null);

        Assert.Equal(shown, _verify.AgentError);
        Assert.Equal("Try again", _verify.AskAgentLabel);
        Assert.Equal(EvidenceKind.AgentMet, Item("R2").Evidence);
        Assert.True(_verify.AskAgentCommand.CanExecute(null));
    }

    [Fact]
    public void SigningOffAndMarkingNotMetAreSavedAndWinOverTheAgent()
    {
        Open();
        Item("R1.1").NoteDraft = "Checked by hand";
        Item("R1.1").SignOffCommand.Execute(null);
        Item("R2").NoteDraft = "Deferred";
        Item("R2").MarkNotMetCommand.Execute(null);

        Assert.Equal(EvidenceKind.SignedOff, Item("R1.1").Evidence);
        Assert.Equal("Checked by hand", Item("R1.1").Detail);
        Assert.True(Item("R1.1").HasUserVerdict);
        Assert.Equal(string.Empty, Item("R1.1").NoteDraft);
        Assert.Equal(EvidenceKind.UserNotMet, Item("R2").Evidence);
        var stored = SpecStatusFile.Read(SpecFolderPath).Verification!.UserVerdictsById();
        Assert.Equal(new UserVerdict("R1.1", true, "Checked by hand"), stored["R1.1"]);

        Item("R2").ClearCommand.Execute(null);
        Assert.Equal(EvidenceKind.None, Item("R2").Evidence);
        Assert.False(SpecStatusFile.Read(SpecFolderPath).Verification!.UserVerdictsById().ContainsKey("R2"));
    }

    [Fact]
    public async Task CloseWritesTheRecordAndTheGateShowsDone()
    {
        var ws = Open();
        _agent.Output = """{"items":[{"id":"R1.1","verdict":"met","reason":"Ok.","references":[]},{"id":"R2","verdict":"met","reason":"Ok.","references":[]}]}""";
        await _verify.AskAgentCommand.ExecuteAsync(null);
        Assert.True(_verify.CanClose);

        _verify.CloseCommand.Execute(null);

        var markdown = File.ReadAllText(Path.Combine(SpecFolderPath, VerificationMarkdown.FileName));
        Assert.Contains("- **Verdict:** Done ✓", markdown);
        Assert.Contains("- **Agent run:** run-1", markdown);
        Assert.Equal(SpecClosure.Done, ws.Gate.Closure);
        Assert.Equal("This spec is closed: Done ✓", _verify.ClosedText);
        Assert.Null(_verify.CloseError);
    }

    [Fact]
    public async Task CloseWithExceptionsNeedsANoteForEachOpenItem()
    {
        var ws = Open();
        Item("R1.1").SignOffCommand.Execute(null);
        Assert.Equal("Add a note to each exception: R2.", _verify.ExceptionsBlockedReason);

        _dialog.Note = null;
        await _verify.CloseWithExceptionsCommand.ExecuteAsync(null);
        Assert.Equal("Add a note to each exception: R2.", _verify.CloseError);
        Assert.Equal(SpecClosure.Open, ws.Gate.Closure);

        _dialog.Note = "Deferred to v2.";
        await _verify.CloseWithExceptionsCommand.ExecuteAsync(null);

        Assert.Equal(SpecClosure.DoneWithExceptions, ws.Gate.Closure);
        Assert.Equal("Deferred to v2.", SpecStatusFile.Read(SpecFolderPath).Verification!.Exceptions!["R2"]);
        Assert.Equal("This spec is closed: Done with exceptions", _verify.ClosedText);
    }

    [Fact]
    public void WithoutIdsTheSpecIsOneItem()
    {
        Open("# Requirements\nUsers can sign in.\n", "- [x] Build it\n");

        var item = Assert.Single(_verify.Items);
        Assert.Equal(VerificationPlan.SpecItemId, item.Id);
        Assert.Null(_verify.OpenTasksWarning);

        item.SignOffCommand.Execute(null);
        Assert.True(_verify.CanClose);
    }

    [Fact]
    public async Task TheLlmAgentRecordsAVerifyRunWithoutTakingOverTheBuildSession()
    {
        var runner = new FakeLlmRunner { ResultToReturn = new LlmRunResult { Success = true, Output = "{}" } };
        var sessions = new FakeRunSessionStore();

        var result = await new LlmVerifyAgent(runner, sessions).RunAsync("prompt", _root, "Verify login", CancellationToken.None);

        Assert.Equal(("{}", "run-1", (string?)null), (result.Output, result.RunId, result.Error));
        Assert.Equal(("prompt", "{}", RunKind.Verify), Assert.Single(sessions.StandaloneRuns));
        Assert.Equal(0, sessions.RecordRunCallCount);
        Assert.Null(runner.LastResumeSessionId);
    }

    internal sealed class FakeVerifyAgent : IVerifyAgent
    {
        private int _runs;

        public string Output { get; set; } = string.Empty;

        public string? Error { get; set; }

        public string Prompt { get; private set; } = string.Empty;

        public string? WorkingDirectory { get; private set; }

        public string? Title { get; private set; }

        public Task<VerifyAgentResult> RunAsync(string prompt, string workingDirectory, string title, CancellationToken cancellationToken)
        {
            (Prompt, WorkingDirectory, Title) = (prompt, workingDirectory, title);
            return Task.FromResult(new VerifyAgentResult(Output, $"run-{++_runs}", Error));
        }
    }

    // Writes the note into every open item, as the user would in the Close dialog.
    private sealed class NotesDialog : ICloseSpecDialog
    {
        public string? Note { get; set; }

        public Task<bool> ShowAsync(VerifySpecViewModel verify)
        {
            foreach (var item in verify.OpenItems)
            {
                item.ExceptionNote = Note ?? string.Empty;
            }

            return Task.FromResult(true);
        }
    }
}
