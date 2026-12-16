using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.Tests.Flow;

public class GitViewModelTests
{
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeGitService _git = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeFlowSpecSource _spec = new();
    private readonly FlowCoordinator _coordinator;

    public GitViewModelTests()
    {
        _workingDirectory.SetCurrent("/repo");
        _coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
    }

    private GitViewModel Create() => new(_git, _coordinator, _dialogs, _settings, _spec);

    private static GitRepositoryState Repo(string branch, params GitChange[] changes) =>
        new(true, branch, false, true, null, 0, 0, changes);

    [Fact]
    public async Task NotARepository_PrimaryInitializesOne()
    {
        var vm = Create();

        await vm.RefreshAsync();

        Assert.True(vm.IsNotRepository);
        Assert.Equal("Initialize a git repository", vm.FlowPrimaryLabel);

        _git.State = Repo("main");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.Contains("init", _git.Calls);
        Assert.True(vm.IsRepository);
    }

    [Fact]
    public async Task UnstagedChanges_PrimaryStagesAll()
    {
        _git.State = Repo("main", new GitChange("a.cs", '.', 'M'), new GitChange("b.cs", '?', '?'));
        var vm = Create();

        await vm.RefreshAsync();

        Assert.Equal("Save 2 files", vm.FlowPrimaryLabel);
        Assert.False(((IFlowStepPage)vm).FlowPrimaryIsKeyboardSafe); // specs/ease-of-use R8.1: commit
        await vm.StageAllCommand.ExecuteAsync(null);
        Assert.Contains("stage a.cs,b.cs", _git.Calls);
    }

    // specs/enforced-code-review R7.3.
    [Fact]
    public async Task ReviewedApply_AddsTheReviewTrailer_UntilCommitted()
    {
        var policy = new FakeReviewPolicyProvider();
        policy.Set(new ReviewPolicy(ReviewMode.Required, 20, 1000, CommitTrailer: true));
        var results = new FakePromptResultStore();
        var apply = new FakeApplyOrchestrationService { PreviewToReturn = new(1, 1), ApplySelectedResultToReturn = new([new FileApplyResult("a.cs", FileApplyOutcome.Applied)]) };
        var tutorial = new TutorialViewModel(results, apply, new FakeApplyHistoryLog(), _dialogs, new FakeLlmRunner(), new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        var review = new CodeReviewViewModel(tutorial, policy, new ReviewQuestionService(new FakeLlmRunner()), results, new FakeRunSessionStore(), new FakeUiDispatcher());
        results.SetResult("t", [new ProposedFileChangeViewModel("a.cs", "new\n", "old\n")], "/repo");
        review.CanApplyAll();
        review.Items[0].IsReviewed = true;
        await tutorial.ApplySelectedCommand.ExecuteAsync(null);
        _git.State = Repo("main", new GitChange("a.cs", 'M', '.'));
        var vm = new GitViewModel(_git, _coordinator, _dialogs, _settings, _spec, review);

        await vm.RefreshAsync();

        Assert.EndsWith("\n\nPaarde-Review: required, 1 file reviewed, 0 questions", vm.CommitMessage);

        _git.State = Repo("main");
        await vm.CommitCommand.ExecuteAsync(null);

        Assert.Contains("Paarde-Review:", _git.LastCommitMessage);
        Assert.Null(review.PendingCommitTrailer);
    }

    [Fact]
    public async Task StagedChanges_PrimaryCommitsWithTheSpecDraftedMessage()
    {
        _spec.Done.Add("Add the widget");
        _git.State = Repo("main", new GitChange("a.cs", 'M', '.'));
        var vm = Create();

        await vm.RefreshAsync();

        Assert.Equal("Save 1 file", vm.FlowPrimaryLabel);
        Assert.StartsWith("Implement demo", vm.CommitMessage);
        Assert.Contains("Add the widget", vm.CommitMessage);

        _git.State = Repo("main");
        await vm.CommitCommand.ExecuteAsync(null);

        Assert.StartsWith("Implement demo", _git.LastCommitMessage);
        Assert.Equal("Finish ✓", vm.FlowPrimaryLabel);
    }

    [Fact]
    public async Task OnTheDefaultBranch_SuggestsATopicBranch()
    {
        _git.State = Repo("main", new GitChange("a.cs", '.', 'M'));
        var vm = Create();

        await vm.RefreshAsync();

        Assert.True(vm.CanSuggestBranch);
        Assert.Equal("spec/demo", vm.BranchSuggestion);

        await vm.CreateBranchCommand.ExecuteAsync(null);
        Assert.Contains("branch spec/demo", _git.Calls);
    }

    [Fact]
    public async Task Push_AsksFirstAndDoesNothingWhenDeclined()
    {
        _git.State = Repo("spec/demo");
        var vm = Create();
        await vm.RefreshAsync();
        Assert.True(vm.CanPush);
        _dialogs.ConfirmResultToReturn = false;

        await vm.PushCommand.ExecuteAsync(null);

        Assert.DoesNotContain(_git.Calls, c => c.StartsWith("push"));

        _dialogs.ConfirmResultToReturn = true;
        await vm.PushCommand.ExecuteAsync(null);

        Assert.Contains("push spec/demo False", _git.Calls);
    }

    [Fact]
    public async Task AFailedOperation_ShowsGitsMessage()
    {
        _git.State = Repo("main", new GitChange("a.cs", '.', 'M'));
        _git.Results.Enqueue(new GitResult(1, string.Empty, "fatal: index.lock exists"));
        var vm = Create();
        await vm.RefreshAsync();

        await vm.StageAllCommand.ExecuteAsync(null);

        Assert.True(vm.StatusIsError);
        Assert.Contains("index.lock", vm.StatusMessage);
    }

    [Fact]
    public async Task FinishFlow_ThenStartNextSpec()
    {
        _git.State = Repo("main");
        var vm = Create();
        await vm.RefreshAsync();

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.True(vm.IsFinished);
        Assert.Equal(FlowStep.Done, _coordinator.CurrentStep);
        Assert.Equal("Next spec →", vm.FlowPrimaryLabel);

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(FlowStep.Spec, _coordinator.CurrentStep);
        Assert.False(vm.IsFinished);
    }

    // One task per run: with spec tasks still open, saving leads to the next task, not Finish.
    [Fact]
    public async Task AfterSaving_WithTasksStillOpen_PrimaryBuildsTheNextTask()
    {
        _spec.Tasks.AddRange([new("T2", "Write the JSON", []), new("T3", "Polish", [])]);
        _git.State = Repo("main", new GitChange("a.cs", 'M', '.'));
        var launcher = new FakePromptLauncher();
        var vm = new GitViewModel(_git, _coordinator, _dialogs, _settings, _spec, promptLauncher: launcher);
        await vm.RefreshAsync();
        _git.State = Repo("main");

        await vm.CommitCommand.ExecuteAsync(null);

        Assert.True(vm.HasOpenTasks);
        Assert.Equal("Build the next task →", vm.FlowPrimaryLabel);
        Assert.True(vm.FlowPrimaryPulse);
        Assert.Equal("2 tasks are still open in this spec. Or finish this spec for now and come back later.", vm.FlowHelp);

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(string.Empty, Assert.Single(launcher.Requests).PromptText);
        Assert.Equal(2, _coordinator.RunNumber);
        Assert.Equal(FlowStep.Implement, _coordinator.CurrentStep);
        Assert.Equal("building T2 Write the JSON", _coordinator.RoundGoal);
    }

    [Fact]
    public async Task FinishingEarly_WithTasksStillOpen_StillWorks()
    {
        _spec.Open.Add("Polish");
        _git.State = Repo("main");
        var vm = Create();
        await vm.RefreshAsync();

        Assert.Equal("Build the next task →", vm.FlowPrimaryLabel);
        Assert.Equal("There's nothing new to save.", vm.FlowInstruction);

        vm.FlowPrimaryCommand!.Execute(null);
        Assert.Equal(FlowStep.Implement, _coordinator.CurrentStep);

        _coordinator.GoTo(FlowStep.Git, FlowEntryReason.User);
        vm.FinishFlowCommand.Execute(null);

        Assert.True(vm.IsFinished);
    }
}
