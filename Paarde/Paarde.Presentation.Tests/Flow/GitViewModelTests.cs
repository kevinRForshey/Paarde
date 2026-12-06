using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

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

        Assert.Equal("Stage all changes", vm.FlowPrimaryLabel);
        await vm.StageAllCommand.ExecuteAsync(null);
        Assert.Contains("stage a.cs,b.cs", _git.Calls);
    }

    [Fact]
    public async Task StagedChanges_PrimaryCommitsWithTheSpecDraftedMessage()
    {
        _spec.Done.Add("Add the widget");
        _git.State = Repo("main", new GitChange("a.cs", 'M', '.'));
        var vm = Create();

        await vm.RefreshAsync();

        Assert.Equal("Commit 1 file", vm.FlowPrimaryLabel);
        Assert.StartsWith("Implement demo", vm.CommitMessage);
        Assert.Contains("Add the widget", vm.CommitMessage);

        _git.State = Repo("main");
        await vm.CommitCommand.ExecuteAsync(null);

        Assert.StartsWith("Implement demo", _git.LastCommitMessage);
        Assert.Equal("Finish flow ✓", vm.FlowPrimaryLabel);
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
        Assert.Equal("Start the next spec →", vm.FlowPrimaryLabel);

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(FlowStep.Spec, _coordinator.CurrentStep);
        Assert.False(vm.IsFinished);
    }
}
