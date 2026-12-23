using Paarde.Core.Contracts.Services;
using Paarde.Core.Specs;
using Paarde.Core.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Flow;

// The guided flow's Build step: Ready → Running → Review / NoChanges → Applied, one big button.
public class BuildStepViewModelTests
{
    private readonly FakeLlmRunner _llm = new() { ResultToReturn = new() { Success = true, Output = "Here's what I did." } };
    private readonly FakePromptResultStore _results = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeApplyOrchestrationService _apply = new();
    private readonly FakeDialogService _dialog = new() { ConfirmResultToReturn = true };
    private readonly FakeFlowSpecSource _spec = new();
    private FlowUndoService? _undo;
    private SpecStepNavigator? _navigator;

    private (BuildStepViewModel Sut, FlowCoordinator Coordinator, PromptViewModel Prompt) CreateSut(FakeReviewPolicyProvider? reviewPolicy = null, bool withUndo = false, bool withNavigator = false, FakeAgentGate? gate = null)
    {
        var prompt = new PromptViewModel(_llm, _settings, new FakeFolderPickerService(), new FakeFilePickerService(), _results, new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), _workingDirectory, new FakeUiDispatcher());
        var tutorial = new TutorialViewModel(_results, _apply, new FakeApplyHistoryLog(), _dialog, _llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        var coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        var review = reviewPolicy is null ? null : new CodeReviewViewModel(tutorial, reviewPolicy, new ReviewQuestionService(_llm), _results, new FakeRunSessionStore(), new FakeUiDispatcher());
        _undo = withUndo ? new FlowUndoService(_apply, _dialog, _spec, coordinator) : null;
        _navigator = withNavigator ? new SpecStepNavigator(coordinator) : null;
        var sut = new BuildStepViewModel(coordinator, prompt, tutorial, _spec, _results, review, _undo, _navigator, gate);
        _workingDirectory.SetCurrent("/repo");
        return (sut, coordinator, prompt);
    }

    // specs/ease-of-use T12 (R1.4): Run agent is off while the agent can't be reached, and says why.
    [Fact]
    public void AgentGateBlocked_TurnsRunAgentOff_AndSaysWhy()
    {
        var gate = new FakeAgentGate();
        var (sut, _, prompt) = CreateSut(gate: gate);
        prompt.PromptText = "Add a --verbose flag";
        sut.OnNavigatedTo(null!);
        Assert.True(sut.RunAgentCommand.CanExecute(null));

        gate.Block();

        Assert.False(sut.RunAgentCommand.CanExecute(null));
        Assert.Equal("Fix the agent setup on the Project step.", sut.FlowHelp);

        gate.Unblock();

        Assert.True(sut.RunAgentCommand.CanExecute(null));
        Assert.NotEqual("Fix the agent setup on the Project step.", sut.FlowHelp);
    }

    [Fact]
    public void WithNothingToBuild_AsksForARequest()
    {
        _spec.OpenSpecPath = null;
        var (sut, coordinator, prompt) = CreateSut(withNavigator: true);

        sut.OnNavigatedTo(null!);

        Assert.True(sut.IsReady);
        Assert.True(sut.IsEditingRequest);
        Assert.False(sut.HasSummary);
        Assert.Equal("Your request", sut.SummaryTitle);
        // specs/ease-of-use T9 (R4.3): no spec open, so the primary goes to the spec picker.
        Assert.Equal("Choose or start a spec →", sut.FlowPrimaryLabel);
        Assert.True(sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal("No spec is open.", sut.FlowInstruction);
        Assert.False(sut.RunAgentCommand.CanExecute(null));

        prompt.PromptText = "Add a --verbose flag";
        Assert.Equal("Run agent", sut.FlowPrimaryLabel);
        Assert.True(sut.FlowPrimaryIsKeyboardSafe);
        prompt.PromptText = string.Empty;

        sut.FlowPrimaryCommand!.Execute(null);
        Assert.Equal(FlowStep.Spec, coordinator.CurrentStep);
    }

    [Fact]
    public void PrepareFromSpec_SummarisesTheOpenItems()
    {
        _spec.Open.AddRange(["Parse the CSV", "Write the JSON"]);
        var (sut, _, prompt) = CreateSut();

        sut.PrepareFromSpec();

        Assert.True(sut.IsReady);
        Assert.False(sut.IsEditingRequest);
        Assert.True(sut.HasSummary);
        Assert.Equal("Build: Parse the CSV", sut.SummaryTitle);
        Assert.Contains("Parse the CSV", prompt.PromptText);
        Assert.Equal("1 more task after this one. You'll choose whether to build the next one or test first.", sut.LaterTasksText);
        Assert.Equal("Ready to build.", sut.FlowInstruction);
        Assert.Same(sut.RunAgentCommand, sut.FlowPrimaryCommand);
        Assert.True(sut.RunAgentCommand.CanExecute(null));

        sut.EditRequestCommand.Execute(null);
        Assert.True(sut.IsEditingRequest);
        sut.EditRequestCommand.Execute(null);
        Assert.False(sut.IsEditingRequest);
    }

    [Fact]
    public async Task RunWithoutFileChanges_ShowsTheAnswerAndOffersRunAgain()
    {
        _spec.Open.Add("Parse the CSV");
        var (sut, _, _) = CreateSut();
        sut.PrepareFromSpec();

        await sut.RunAgentCommand.ExecuteAsync(null);

        Assert.True(sut.IsNoChanges);
        Assert.True(sut.ShowOutput);
        Assert.False(sut.ShowChanges);
        Assert.Equal("Run again", sut.FlowPrimaryLabel);

        sut.RunAgainCommand.Execute(null);

        Assert.True(sut.IsReady);
    }

    // specs/ease-of-use T15 (R1.5): a run that failed to sign in points at the Project step.
    [Fact]
    public async Task SignInFailure_PointsAtTheProjectStep()
    {
        _spec.Open.Add("Parse the CSV");
        _llm.ResultToReturn = new() { Success = false, ExitCode = 1, ErrorMessage = "Invalid API key · Please run /login" };
        var (sut, coordinator, prompt) = CreateSut();
        sut.PrepareFromSpec();

        await sut.RunAgentCommand.ExecuteAsync(null);

        Assert.True(sut.IsReady);
        Assert.True(prompt.IsSignInProblem);
        Assert.EndsWith(PromptViewModel.SignInProblemText, prompt.StatusMessage);
        Assert.Equal("Fix sign-in on the Project step →", sut.FlowPrimaryLabel);
        Assert.True(sut.FlowPrimaryIsNavigationOnly);

        sut.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(FlowStep.Folder, coordinator.CurrentStep);
    }

    [Fact]
    public async Task OtherFailures_AreNotSignInProblems()
    {
        _spec.Open.Add("Parse the CSV");
        _llm.ResultToReturn = new() { Success = false, ExitCode = 1, ErrorMessage = "Credit balance is too low" };
        var (sut, _, prompt) = CreateSut();
        sut.PrepareFromSpec();

        await sut.RunAgentCommand.ExecuteAsync(null);

        Assert.False(prompt.IsSignInProblem);
        Assert.Equal("Run agent", sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task EnforcedReview_ShowsTheReview_AndSaysWhyApplyIsDisabled()
    {
        var policy = new FakeReviewPolicyProvider();
        policy.Set(ReviewMode.Required);
        _spec.Open.Add("Parse the CSV");
        var (sut, _, _) = CreateSut(policy);
        sut.PrepareFromSpec();
        await sut.RunAgentCommand.ExecuteAsync(null);
        var callsBeforeReview = _llm.CallCount;

        _results.SetResult("tutorial", [new ProposedFileChangeViewModel("a.txt", "proposed", "original")], "/repo");
        sut.CodeReview!.CanApplyAll();

        Assert.True(sut.ShowCodeReview);
        Assert.Equal("Apply 1 change", sut.FlowPrimaryLabel);
        Assert.False(sut.FlowPrimaryIsKeyboardSafe); // specs/ease-of-use R8.1
        Assert.False(sut.FlowPrimaryCommand!.CanExecute(null));
        Assert.Equal("Review 1 more file to apply.", sut.FlowHelp);
        Assert.Equal(callsBeforeReview, _llm.CallCount);

        sut.CodeReview.Items[0].IsReviewed = true;

        Assert.True(sut.FlowPrimaryCommand!.CanExecute(null));
    }

    [Fact]
    public async Task ReviewOff_LeavesTheBuildStepAsItWas()
    {
        _spec.Open.Add("Parse the CSV");
        var (sut, _, _) = CreateSut(new FakeReviewPolicyProvider());
        sut.PrepareFromSpec();
        await sut.RunAgentCommand.ExecuteAsync(null);
        var calls = _llm.CallCount;

        _results.SetResult("tutorial", [new ProposedFileChangeViewModel("a.txt", "proposed", "original")], "/repo");

        Assert.False(sut.ShowCodeReview);
        Assert.True(sut.FlowPrimaryCommand!.CanExecute(null));
        Assert.Equal("Pick a file to see what changed. Untick anything you don't want.", sut.FlowHelp);
        Assert.Equal(calls, _llm.CallCount);
    }

    [Fact]
    public async Task ProposedChanges_ReviewThenApplyThenTest()
    {
        _spec.Open.Add("Parse the CSV");
        var (sut, coordinator, _) = CreateSut();
        sut.PrepareFromSpec();
        await sut.RunAgentCommand.ExecuteAsync(null);

        _results.SetResult("tutorial", [new ProposedFileChangeViewModel("a.txt", "proposed", "original")], "/repo");

        Assert.True(sut.IsReview);
        Assert.True(sut.ShowChanges);
        Assert.Equal("Apply 1 change", sut.FlowPrimaryLabel);

        _apply.PreviewToReturn = new(1, 1);
        _apply.ApplySelectedResultToReturn = new ApplyBatchResult([new FileApplyResult("a.txt", FileApplyOutcome.Applied)]);
        await sut.Review.ApplySelectedCommand.ExecuteAsync(null);

        Assert.True(sut.IsApplied);
        Assert.True(sut.FlowPrimaryPulse);
        Assert.True(sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal("Test it →", sut.FlowPrimaryLabel);

        sut.GoToTestCommand.Execute(null);

        Assert.Equal(FlowStep.Test, coordinator.CurrentStep);
    }

    [Fact]
    public async Task ANewRound_StartsFromReady()
    {
        _spec.Open.Add("Parse the CSV");
        var (sut, coordinator, _) = CreateSut();
        sut.PrepareFromSpec();
        await sut.RunAgentCommand.ExecuteAsync(null);
        Assert.True(sut.IsNoChanges);

        coordinator.StartNextRun(FlowEntryReason.Fix, "fix it");

        Assert.True(sut.IsReady);
    }

    // Test's "Fix it": the failures go straight to the agent, not back to "Ready to build".
    [Fact]
    public async Task ArrivingForAFix_RunsTheFixRequest_Once()
    {
        _spec.Open.Add("Parse the CSV");
        var (sut, coordinator, prompt) = CreateSut();
        sut.PrepareFromSpec();
        await sut.RunAgentCommand.ExecuteAsync(null);
        var callsBefore = _llm.CallCount;

        prompt.LoadLaunchRequest(new PromptLaunchRequest("Fix the failing test", "/repo", AutoRun: false, "Fix 1 failed check"));
        coordinator.StartNextRun(FlowEntryReason.Fix, "fixing 1 failed check");
        sut.OnNavigatedTo(null!);
        await sut.RunAgentCommand.ExecutionTask!;

        Assert.True(_llm.CallCount > callsBefore);
        Assert.Contains(_llm.AllPrompts.Skip(callsBefore), p => p.Contains("Fix the failing test"));
        Assert.True(sut.IsNoChanges);
        var callsAfterFix = _llm.CallCount;

        sut.RunAgainCommand.Execute(null);
        sut.OnNavigatedTo(null!);

        Assert.Equal(callsAfterFix, _llm.CallCount);
        Assert.Equal("Ready to fix the failed checks.", sut.FlowInstruction);
    }

    [Fact]
    public void Stop_WhenNothingIsRunning_DoesNothing()
    {
        var (sut, _, _) = CreateSut();

        sut.StopCommand.Execute(null);

        Assert.False(sut.IsRunning);
    }

    // specs/sdd-workflow T20 (R6.1, R2.7): task IDs, covered requirements and the gate.
    [Fact]
    public void PrepareFromSpec_ListsTasksWithIdsCoverageAndTheSpecDocuments()
    {
        _spec.Tasks.AddRange([new("T3", "Parse the CSV", ["R1.1", "R1.2"]), new("#4", "Polish", [])]);
        _spec.RequirementsText = "# R\n- **R1.1** Read CSV.\n";
        _spec.DesignText = "# D\nA parser.\n";
        var (sut, _, prompt) = CreateSut();

        sut.PrepareFromSpec();

        Assert.True(sut.HasTasks);
        Assert.Equal(["T3"], sut.Tasks.Select(t => t.Id));
        Assert.False(sut.IsBlocked);
        Assert.Equal("Build T3: Parse the CSV", sut.SummaryTitle);
        Assert.Equal(["T3 Parse the CSV · R1.1, R1.2"], prompt.RequestSummaryItems);
        Assert.Contains("- [T3] Parse the CSV (covers R1.1, R1.2)", prompt.PromptText);
        Assert.Contains("Later tasks (for context only, don't build these now):\n- [#4] Polish", prompt.PromptText.ReplaceLineEndings("\n"));
        Assert.Contains("The spec's requirements.md and design.md are below for context.", prompt.PromptText);
        Assert.Contains("- **R1.1** Read CSV.", prompt.PromptText);
        Assert.Contains("A parser.", prompt.PromptText);
        Assert.Contains("include its ID (T3) in `completedTasks`", prompt.PromptText);
    }

    // specs/spec-closed-loop T16 (R2.1): the run's result names the spec and task it built, so
    // applying it is traced; the next, unlaunched run names none.
    [Fact]
    public async Task RunAgent_PassesTheSpecTaskOnToTheResult()
    {
        _spec.Tasks.Add(new("T3", "Parse the CSV", []));
        var (sut, _, prompt) = CreateSut();
        sut.PrepareFromSpec();

        await sut.RunAgentCommand.ExecuteAsync(null);

        Assert.Equal(new BuildTarget("/repo/specs/demo", ["T3"]), _results.Target, TargetComparer.Instance);

        prompt.PromptText = "something else";
        await prompt.RunPromptCommand.ExecuteAsync(null);

        Assert.Null(_results.Target);
    }

    private sealed class TargetComparer : IEqualityComparer<BuildTarget?>
    {
        public static readonly TargetComparer Instance = new();

        public bool Equals(BuildTarget? x, BuildTarget? y) =>
            x is null ? y is null : y is not null && x.SpecFolder == y.SpecFolder && x.TaskIds.SequenceEqual(y.TaskIds);

        public int GetHashCode(BuildTarget? obj) => 0;
    }

    [Fact]
    public void PrepareFromSpec_WhenTheGateSaysNo_RefusesAndPointsBackToSpec()
    {
        _spec.Tasks.Add(new("T1", "Parse the CSV", []));
        _spec.CanBuild = false;
        _spec.BuildBlockedReason = "Approve the design first.";
        _spec.SuggestedPhase = SpecPhase.Design;
        var (sut, coordinator, prompt) = CreateSut(withNavigator: true);
        SpecPhase? requested = null;
        _navigator!.PhaseRequested += (_, phase) => requested = phase;

        sut.PrepareFromSpec();

        Assert.True(sut.IsBlocked);
        Assert.Equal("Nothing to build yet", sut.SummaryTitle);
        Assert.False(sut.HasTasks);
        Assert.False(sut.IsEditingRequest);
        Assert.Equal(string.Empty, prompt.PromptText);
        // specs/ease-of-use T9 (R4.2): straight to the phase that blocks the build.
        Assert.Equal("Open the design →", sut.FlowPrimaryLabel);
        Assert.Equal("This spec isn't ready to build yet.", sut.FlowInstruction);
        Assert.Equal("Approve the design first.", sut.FlowHelp);
        Assert.Equal(SpecGate.ApproveDesignFirst, coordinator.BuildWaitingReason);

        sut.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(FlowStep.Spec, coordinator.CurrentStep);
        Assert.Equal(SpecPhase.Design, requested);
    }

    [Fact]
    public void ANewRound_ForgetsTheTasks()
    {
        _spec.Tasks.Add(new("T1", "Parse the CSV", []));
        var (sut, coordinator, _) = CreateSut();
        sut.PrepareFromSpec();

        coordinator.StartNextRun(FlowEntryReason.Fix, "fixing");

        Assert.False(sut.HasTasks);
        Assert.False(sut.IsBlocked);
    }

    // specs/ease-of-use R3.1, R3.3: Undo restores the files, unticks the task and goes back to
    // Ready with the same task.
    [Fact]
    public async Task UndoAfterApply_ReturnsToReadyWithTheSameTask()
    {
        _spec.Tasks.AddRange([new("T1", "Parse the CSV", []), new("T2", "Write the JSON", [])]);
        _apply.TryUndoLastApplyResultToReturn = true;
        _apply.UndoLastApplyRevertResultToReturn = new RevertResult([new RevertFileResult("a.txt", true)]);
        var (sut, _, _) = CreateSut(withUndo: true);
        sut.PrepareFromSpec();
        await ApplyOneChangeAsync(sut);
        await sut.PendingTaskTick;

        Assert.True(sut.CanUndoChanges);
        Assert.Equal(["a.txt"], _undo!.Batch!.Files);
        Assert.Equal(["T1"], _undo.Batch.TaskIds);

        await sut.UndoChangesCommand.ExecuteAsync(null);

        Assert.True(sut.IsReady);
        Assert.False(sut.CanUndoChanges);
        Assert.Equal(["T1"], _spec.MarkedOpen);
        Assert.Equal("T1", Assert.Single(sut.Tasks).Id);
        Assert.Equal("Undid the changes to 1 file. Unticked T1.", sut.FlowHelp);
    }

    // One task per run: applying ticks the task, then offers the next task or Test.
    [Fact]
    public async Task Apply_TicksTheTask_AndOffersTheNextOne()
    {
        _spec.Tasks.AddRange([new("T1", "Parse the CSV", []), new("T2", "Write the JSON", [])]);
        var (sut, coordinator, prompt) = CreateSut();
        sut.PrepareFromSpec();
        await ApplyOneChangeAsync(sut);
        await sut.PendingTaskTick;

        Assert.Equal(["T1"], _spec.MarkedDone);
        Assert.StartsWith("Marked T1 done", sut.TaskDoneText);
        Assert.True(sut.HasNextTask);
        Assert.Equal("Build the next task: T2 Write the JSON", sut.NextTaskLabel);
        Assert.Equal("Test it →", sut.FlowPrimaryLabel);
        Assert.Equal("The changes are in. Build the next task, or test, review and commit first.", sut.FlowInstruction);
        var run = coordinator.RunNumber;

        sut.BuildNextTaskCommand.Execute(null);

        Assert.Equal(run + 1, coordinator.RunNumber);
        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
        Assert.True(sut.IsReady);
        Assert.False(sut.HasNextTask);
        Assert.Equal("Build T2: Write the JSON", sut.SummaryTitle);
        Assert.Contains("- [T2] Write the JSON", prompt.PromptText);
        Assert.DoesNotContain("Parse the CSV", prompt.PromptText);
        Assert.Null(sut.LaterTasksText);
    }

    [Fact]
    public async Task Apply_OfTheLastTask_OffersOnlyTest()
    {
        _spec.Tasks.Add(new("T1", "Parse the CSV", []));
        var (sut, _, _) = CreateSut();
        sut.PrepareFromSpec();
        await ApplyOneChangeAsync(sut);
        await sut.PendingTaskTick;

        Assert.Equal(["T1"], _spec.MarkedDone);
        Assert.False(sut.HasNextTask);
        Assert.Equal(string.Empty, sut.NextTaskLabel);
        Assert.Equal("The changes are in. Now let's check they work.", sut.FlowInstruction);
    }

    [Fact]
    public async Task Apply_OfATaskWithoutAnId_TicksNothing()
    {
        _spec.Open.AddRange(["Parse the CSV", "Write the JSON"]);
        var (sut, _, _) = CreateSut();
        sut.PrepareFromSpec();
        await ApplyOneChangeAsync(sut);
        await sut.PendingTaskTick;

        Assert.Empty(_spec.MarkedDone);
        Assert.Null(sut.TaskDoneText);
        Assert.True(sut.HasNextTask);
    }

    [Fact]
    public async Task Apply_WhenTheTickFails_SaysSo()
    {
        _spec.Tasks.Add(new("T1", "Parse the CSV", []));
        var (sut, _, _) = CreateSut();
        sut.PrepareFromSpec();
        _spec.Tasks.Clear();
        _spec.CanBuild = false;
        await ApplyOneChangeAsync(sut);
        await sut.PendingTaskTick;

        Assert.Equal("Couldn't tick T1 in the task list. Tick it on the Spec step instead.", sut.TaskDoneText);
    }

    private async Task ApplyOneChangeAsync(BuildStepViewModel sut)
    {
        await sut.RunAgentCommand.ExecuteAsync(null);
        _results.SetResult("tutorial", [new ProposedFileChangeViewModel("a.txt", "proposed", "original")], "/repo");
        _apply.PreviewToReturn = new(1, 1);
        _apply.ApplySelectedResultToReturn = new ApplyBatchResult([new FileApplyResult("a.txt", FileApplyOutcome.Applied)]);
        await sut.Review.ApplySelectedCommand.ExecuteAsync(null);
    }
}
