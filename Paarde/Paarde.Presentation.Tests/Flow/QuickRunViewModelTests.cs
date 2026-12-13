using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Planning;

namespace Paarde.Presentation.Tests.Flow;

// specs/quick-run T6: one prompt → plan, build each task, test and fix, commit, push.
public class QuickRunViewModelTests : IDisposable
{
    private const string Plan = "# Tasks\n\n- [ ] T1 Add the parser\n- [ ] T2 Wire up the flag\n";

    private readonly string _root = Directory.CreateTempSubdirectory("PaardeQuickRun_").FullName;
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeGitService _git = new();
    private readonly FakeBuildTestRunner _checks = new();
    private readonly FakeApplyOrchestrationService _apply = new();
    private readonly FakeReviewPolicyProvider _review = new();
    private readonly FakeAgent _agent = new();
    private readonly FlowCoordinator _coordinator;

    public QuickRunViewModelTests()
    {
        _workingDirectory.SetCurrent(_root);
        _coordinator = new FlowCoordinator(new FakeNavigationService(), _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, "dotnet build").Wait();
        _apply.ApplySelectedResultToReturn = new([new FileApplyResult("src/Parser.cs", FileApplyOutcome.Applied)]);
        _git.State = new GitRepositoryState(true, "main", false, true, "origin/main", 0, 0, []);
        _agent.PlanText = Plan;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // specs/ease-of-use T12 (R1.4): quick run is off while the agent can't be reached.
    [Fact]
    public void AgentGateBlocked_BlocksStart_WithTheReason()
    {
        var gate = new FakeAgentGate();
        var vm = new QuickRunViewModel(_coordinator, _agent, _apply, _checks, _git, _settings, _review, agentGate: gate) { Prompt = "Add a flag" };
        Assert.True(vm.StartCommand.CanExecute(null));

        gate.Block();

        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.Equal("Fix the agent setup on the Project step.", vm.BlockedReason);
        Assert.Equal(vm.BlockedReason, vm.FooterHelp);
    }

    private QuickRunViewModel Create(string prompt = "Add a --verbose flag")
    {
        var vm = new QuickRunViewModel(_coordinator, _agent, _apply, _checks, _git, _settings, _review) { Prompt = prompt };
        return vm;
    }

    private static CommandResult Pass => new(0, "ok", string.Empty, TimeSpan.Zero);

    private static CommandResult Fail => new(1, "error CS0001: broken", string.Empty, TimeSpan.Zero);

    private static async Task RunAsync(QuickRunViewModel vm)
    {
        Assert.True(vm.StartCommand.CanExecute(null));
        await vm.StartCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task HappyPath_PlansBuildsEachTaskTestsCommitsAndPushes()
    {
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.Equal([RunKind.SpecDraft, RunKind.Build, RunKind.Build], _agent.Calls.Select(c => c.Kind));
        Assert.Empty(QuickSpec.OpenTasks(vm.TasksPath!));
        Assert.Equal(["dotnet build"], _checks.CommandsRun);
        Assert.False(_apply.LastAllowProtectedPaths);
        Assert.False(_apply.LastStageAppliedFiles);

        var specFolder = Path.GetRelativePath(_root, Path.GetDirectoryName(vm.TasksPath!)!).Replace('\\', '/');
        Assert.Equal($"stage src/Parser.cs,{specFolder}/tasks.md,{specFolder}/spec.json", _git.Calls[0]);
        Assert.Equal(["commit", "push main True"], _git.Calls.Skip(1));
        Assert.Contains("T1 Add the parser", _git.LastCommitMessage);
        Assert.Equal(FlowStep.Git, _coordinator.CurrentStep);
        Assert.True(_coordinator.IsStepDone(FlowStep.Test));
    }

    [Fact]
    public async Task Plan_IsSavedAsAnApprovedQuickSpec()
    {
        var vm = Create();

        await RunAsync(vm);

        var status = SpecStatusFile.Read(Path.GetDirectoryName(vm.TasksPath!)!);
        Assert.Equal(SpecKind.Quick, status.Kind);
        Assert.NotNull(status.GetApproval(SpecPhase.Tasks));
    }

    [Fact]
    public async Task FailingCheck_GoesBackToTheAgentThenCommits()
    {
        _checks.ResultsToReturn.Enqueue(Fail);
        _checks.ResultsToReturn.Enqueue(Pass);
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.Equal(4, _agent.Calls.Count);
        Assert.Contains("error CS0001: broken", _agent.Calls[^1].Prompt);
        Assert.Contains("commit", _git.Calls);
    }

    [Fact]
    public async Task StillFailingAfterMaxFixes_StopsWithoutCommitting()
    {
        for (var i = 0; i <= QuickRunViewModel.MaxFixAttempts; i++)
        {
            _checks.ResultsToReturn.Enqueue(Fail);
        }

        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Failed, vm.Stage);
        Assert.Equal(3 + QuickRunViewModel.MaxFixAttempts, _agent.Calls.Count);
        Assert.Contains("Nothing was committed", vm.ErrorText);
        Assert.DoesNotContain(_git.Calls, c => c.StartsWith("stage", StringComparison.Ordinal) || c == "commit");
    }

    [Fact]
    public async Task CheckTimeout_CountsAsAFailure()
    {
        _checks.ThrowOperationCanceledOnNextRun = true;
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.Contains("Timed out", _agent.Calls[^1].Prompt);
    }

    [Fact]
    public async Task AgentCancelled_StopsWithoutCommitting()
    {
        _agent.CancelOnCall = 2;
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Cancelled, vm.Stage);
        Assert.Empty(_git.Calls);
        Assert.Empty(_checks.CommandsRun);
    }

    [Fact]
    public async Task AgentError_FailsWithItsMessage()
    {
        _agent.ErrorOnCall = (1, "Claude Code isn't installed.");
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Failed, vm.Stage);
        Assert.Equal("Claude Code isn't installed.", vm.ErrorText);
    }

    [Fact]
    public async Task PlanWithoutTasks_Fails()
    {
        _agent.PlanText = "# Tasks\n\nNothing to do.\n";
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Failed, vm.Stage);
        Assert.Single(_agent.Calls);
    }

    [Fact]
    public async Task ApplyConflict_FailsAndNamesTheFile()
    {
        _apply.ApplySelectedResultToReturn = new([new FileApplyResult("src/Parser.cs", FileApplyOutcome.Conflict)]);
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Failed, vm.Stage);
        Assert.Contains("src/Parser.cs (changed on disk)", vm.ErrorText);
        Assert.Empty(_git.Calls);
    }

    [Fact]
    public async Task PushOff_CommitsOnly()
    {
        var vm = Create();
        vm.PushWhenDone = false;

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.DoesNotContain(_git.Calls, c => c.StartsWith("push", StringComparison.Ordinal));
        Assert.Contains("commit", _git.Calls);
    }

    [Fact]
    public async Task NoUpstream_PushesAndSetsOne()
    {
        _git.State = _git.State with { Upstream = null };
        var vm = Create();

        await RunAsync(vm);

        Assert.Contains("push main False", _git.Calls);
    }

    [Fact]
    public async Task NotARepository_FinishesWithoutCommitting()
    {
        _git.State = GitRepositoryState.NotARepository;
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.Empty(_git.Calls);
    }

    // specs/ease-of-use T7 (R3.1, R3.4): uncommitted, the last task's apply and tick can be undone.
    [Fact]
    public async Task NotARepository_LeavesTheLastTaskToUndo()
    {
        _git.State = GitRepositoryState.NotARepository;
        var undo = new FlowUndoService(_apply, new FakeDialogService(), new FakeFlowSpecSource { OpenSpecPath = null }, _coordinator);
        var vm = new QuickRunViewModel(_coordinator, _agent, _apply, _checks, _git, _settings, _review, undo: undo) { Prompt = "Add a --verbose flag" };

        await RunAsync(vm);

        Assert.Equal(["src/Parser.cs"], undo.Batch!.Files);
        Assert.Equal(["T2"], undo.Batch.TaskIds);
        Assert.Equal(vm.TasksPath, undo.Batch.SpecPath);
    }

    [Fact]
    public async Task Committed_LeavesNothingToUndo()
    {
        var undo = new FlowUndoService(_apply, new FakeDialogService(), new FakeFlowSpecSource(), _coordinator);
        var vm = new QuickRunViewModel(_coordinator, _agent, _apply, _checks, _git, _settings, _review, undo: undo) { Prompt = "Add a --verbose flag" };

        await RunAsync(vm);

        Assert.False(undo.HasBatch);
    }

    [Fact]
    public async Task PushFails_ReportsItAfterTheCommit()
    {
        _git.Results.Enqueue(new GitResult(0, string.Empty, string.Empty));
        _git.Results.Enqueue(new GitResult(0, string.Empty, string.Empty));
        _git.Results.Enqueue(new GitResult(1, string.Empty, "rejected: non-fast-forward"));
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Failed, vm.Stage);
        Assert.Contains("pushing failed", vm.ErrorText);
    }

    [Fact]
    public void BlankPrompt_CannotStart()
    {
        var vm = Create(prompt: "  ");

        Assert.False(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public void ReviewEnforced_CannotStart()
    {
        var vm = Create();

        _review.Set(ReviewMode.Required);

        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.Contains("Code review is enforced", vm.BlockedReason);
    }

    [Fact]
    public async Task Reset_ClearsAFinishedRun()
    {
        var vm = Create();
        await RunAsync(vm);

        vm.ResetCommand.Execute(null);

        Assert.Equal(QuickRunStage.Idle, vm.Stage);
        Assert.Empty(vm.Log);
        Assert.Equal(string.Empty, vm.Prompt);
        Assert.Null(vm.RunPrompt);
    }

    // specs/quick-run T8 (R7.1): starting moves the prompt out of the box, which stays editable.
    [Fact]
    public async Task Start_MovesThePromptOutOfTheBox()
    {
        var vm = Create("  Add a --verbose flag  ");

        await RunAsync(vm);

        Assert.Equal(string.Empty, vm.Prompt);
        Assert.Equal("Add a --verbose flag", vm.RunPrompt);
        Assert.True(vm.HasRunPrompt);
        Assert.Contains("Add a --verbose flag", _agent.Calls[0].Prompt);
    }

    // R7.1: while a run goes on, the next prompt can be typed, but not started.
    [Fact]
    public async Task WhileRunning_TheBoxTakesTheNextPrompt()
    {
        var gate = new TaskCompletionSource();
        _agent.Gate = gate.Task;
        var vm = Create();
        var run = vm.StartCommand.ExecuteAsync(null);

        vm.Prompt = "Then add a --quiet flag";

        Assert.True(vm.IsRunning);
        Assert.False(vm.CanChangeOptions);
        Assert.False(vm.StartCommand.CanExecute(null));
        gate.SetResult();
        await run;
        Assert.Equal("Then add a --quiet flag", vm.Prompt);
        Assert.True(vm.StartCommand.CanExecute(null));
    }

    // specs/quick-run T9 (R7.2): a prompt over the task-list limit isn't planned; it's handed off.
    [Fact]
    public async Task LongPrompt_IsHandedOffWithoutRunningTheAgent()
    {
        var text = string.Join(' ', Enumerable.Repeat("word", PlanningSuggester.TaskListMaxWords + 1));
        var vm = Create(text);
        QuickRunHandoff? handoff = null;
        var finished = false;
        vm.HandedOff += (_, h) => handoff = h;
        vm.Finished += (_, _) => finished = true;

        await RunAsync(vm);

        Assert.Empty(_agent.Calls);
        Assert.Equal(QuickRunStage.HandedOff, vm.Stage);
        Assert.True(vm.IsFinished);
        Assert.Equal(text, handoff!.Prompt);
        Assert.Null(handoff.TasksPath);
        Assert.Equal(handoff.Reason, vm.Log.Single().Text);
        Assert.False(finished);
    }

    // R7.3: a plan over MaxQuickTasks is saved unapproved and handed off; nothing is built.
    [Fact]
    public async Task BigPlan_IsSavedUnapproved_AndHandedOff()
    {
        _agent.PlanText = "# Tasks\n\n" + string.Concat(Enumerable.Range(1, QuickRunViewModel.MaxQuickTasks + 1).Select(i => $"- [ ] T{i} Step {i}\n"));
        var vm = Create();
        QuickRunHandoff? handoff = null;
        vm.HandedOff += (_, h) => handoff = h;

        await RunAsync(vm);

        Assert.Equal([RunKind.SpecDraft], _agent.Calls.Select(c => c.Kind));
        Assert.Equal(QuickRunStage.HandedOff, vm.Stage);
        Assert.NotNull(handoff!.TasksPath);
        var status = SpecStatusFile.Read(Path.GetDirectoryName(handoff.TasksPath)!);
        Assert.Equal(SpecKind.Quick, status.Kind);
        Assert.Null(status.GetApproval(SpecPhase.Tasks));
        Assert.Equal(QuickRunViewModel.MaxQuickTasks + 1, QuickSpec.OpenTasks(handoff.TasksPath).Count);
        Assert.Empty(_git.Calls);
        Assert.Contains(handoff.Reason, vm.Log.Select(l => l.Text));
    }

    // R7.3: exactly MaxQuickTasks is still a quick run.
    [Fact]
    public async Task PlanAtTheLimit_IsBuilt()
    {
        _agent.PlanText = "# Tasks\n\n" + string.Concat(Enumerable.Range(1, QuickRunViewModel.MaxQuickTasks).Select(i => $"- [ ] T{i} Step {i}\n"));
        var vm = Create();

        await RunAsync(vm);

        Assert.Equal(QuickRunStage.Done, vm.Stage);
        Assert.Equal(QuickRunViewModel.MaxQuickTasks, _agent.Calls.Count(c => c.Kind == RunKind.Build));
    }

    // Plans with PlanText, then proposes one file per build or fix run.
    private sealed class FakeAgent : IQuickRunAgent
    {
        public string PlanText { get; set; } = string.Empty;

        public int CancelOnCall { get; set; }

        public (int Call, string Message)? ErrorOnCall { get; set; }

        public List<(string Prompt, RunKind Kind)> Calls { get; } = [];

        public PromptViewModel? Prompt => null;

        // When set, every run waits for it, so a test can act while the run is going.
        public Task? Gate { get; set; }

        public async Task<QuickAgentResult> RunAsync(string promptText, string workingDirectory, RunKind kind, string? title, CancellationToken cancellationToken)
        {
            if (Gate is { } gate)
            {
                await gate;
            }

            return await RunCore(promptText, kind);
        }

        private Task<QuickAgentResult> RunCore(string promptText, RunKind kind)
        {
            Calls.Add((promptText, kind));
            if (Calls.Count == CancelOnCall)
            {
                return Task.FromResult(QuickAgentResult.WasCancelled);
            }

            if (ErrorOnCall is { } error && error.Call == Calls.Count)
            {
                return Task.FromResult(QuickAgentResult.Failed(error.Message));
            }

            var file = kind == RunKind.SpecDraft
                ? new ProposedFileChangeViewModel("specs/plan/tasks.md", PlanText)
                : new ProposedFileChangeViewModel("src/Parser.cs", "class Parser {}");
            return Task.FromResult(new QuickAgentResult([file]));
        }
    }
}
