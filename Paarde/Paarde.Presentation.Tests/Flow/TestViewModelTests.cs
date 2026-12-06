using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.Flow;

public class TestViewModelTests
{
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeBuildTestRunner _runner = new();
    private readonly FakeFlowSpecSource _spec = new();
    private readonly FakePromptLauncher _launcher = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FlowCoordinator _coordinator;

    public TestViewModelTests()
    {
        _workingDirectory.SetCurrent("/repo");
        _coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
    }

    private async Task<TestViewModel> CreateAsync(string? build = "dotnet build", string? test = "dotnet test")
    {
        if (build != null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, build);
        }

        if (test != null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.TestCommand, test);
        }

        return new TestViewModel(_coordinator, _runner, _settings, _spec, _launcher, _dialogs, _navigation);
    }

    private static CommandResult Ok() => new(0, "ok", string.Empty, TimeSpan.FromSeconds(2));

    private static CommandResult Fail(string output) => new(1, output, string.Empty, TimeSpan.FromSeconds(1));

    [Fact]
    public async Task ArrivingWithNext_RunsTheChecksAndRecommendsGitWhenAllIsDone()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        _runner.ResultsToReturn.Enqueue(Ok());
        _runner.ResultsToReturn.Enqueue(Ok());

        await vm.ArriveAsync();

        Assert.Equal(["dotnet build", "dotnet test"], _runner.CommandsRun);
        Assert.All(vm.Checks, c => Assert.Equal(CheckState.Passed, c.State));
        Assert.Equal(FlowOutcome.ContinueToGit, vm.Outcome);
        Assert.Equal("Next: Commit in Git →", vm.FlowPrimaryLabel);
        Assert.True(vm.FlowPrimaryIsNavigationOnly);
        Assert.Single(vm.Timeline);
    }

    [Fact]
    public async Task ArrivingByClickingTheRail_DoesNotRunChecks()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.User);

        await vm.ArriveAsync();

        Assert.Empty(_runner.CommandsRun);
        Assert.Null(vm.Outcome);
        Assert.Equal("Run checks", vm.FlowPrimaryLabel);
        Assert.False(vm.FlowPrimaryIsNavigationOnly);
    }

    [Fact]
    public async Task ArrivingFromTheNavPaneAfterAnEarlierFlowNext_DoesNotRunChecks()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        _coordinator.SetActivePage(vm);

        await vm.ArriveAsync();

        Assert.Empty(_runner.CommandsRun);
    }

    [Fact]
    public async Task AFailedBuild_SkipsTheRestAndFixSendsTheExcerptToCompose()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);
        _runner.ResultsToReturn.Enqueue(Fail("Foo.cs(3,1): error CS1002: ; expected"));

        await vm.ArriveAsync();

        Assert.Single(_runner.CommandsRun);
        Assert.Equal(CheckState.Failed, vm.Checks[0].State);
        Assert.Equal(CheckState.Skipped, vm.Checks[1].State);
        Assert.Contains("CS1002", vm.Checks[0].Excerpt);
        Assert.Equal(FlowOutcome.FixAndReimplement, vm.Outcome);

        vm.FlowPrimaryCommand!.Execute(null);

        var request = Assert.Single(_launcher.Requests);
        Assert.Contains("CS1002", request.PromptText);
        Assert.Equal(2, _coordinator.RunNumber);
        Assert.Equal(FlowStep.Implement, _coordinator.CurrentStep);
    }

    [Fact]
    public async Task OpenSpecItems_RecommendAnotherRun()
    {
        var vm = await CreateAsync();
        _spec.Open.Add("Add the widget");
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);

        await vm.ArriveAsync();

        Assert.Equal(FlowOutcome.NextRun, vm.Outcome);
        Assert.Equal("Next: Start run 2 →", vm.FlowPrimaryLabel);
        Assert.True(vm.HasOpenItems);

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Contains("Add the widget", Assert.Single(_launcher.Requests).PromptText);
        Assert.Equal(2, _coordinator.RunNumber);
    }

    [Fact]
    public async Task MarkingTheSpecForRework_RecommendsReworkAndGoesBackToSpec()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        await vm.ArriveAsync();

        vm.SpecNeedsRework = true;

        Assert.Equal(FlowOutcome.ReworkSpec, vm.Outcome);
        vm.FlowPrimaryCommand!.Execute(null);
        Assert.Equal(FlowStep.Spec, _coordinator.CurrentStep);
        Assert.Equal(FlowEntryReason.Rework, _coordinator.LastEntryReason);
    }

    [Fact]
    public async Task ContinuingToGitAgainstTheRecommendation_AsksFirst()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        _runner.ResultsToReturn.Enqueue(Fail("boom"));
        await vm.ArriveAsync();
        _dialogs.ConfirmResultToReturn = false;

        await vm.ContinueToGitCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialogs.ConfirmCallCount);
        Assert.Equal(FlowStep.Test, _coordinator.CurrentStep);

        _dialogs.ConfirmResultToReturn = true;
        await vm.ContinueToGitCommand.ExecuteAsync(null);

        Assert.Equal(FlowStep.Git, _coordinator.CurrentStep);
        Assert.True(_coordinator.IsStepDone(FlowStep.Test));
    }

    [Fact]
    public async Task NoChecksConfigured_ShowsTheEmptyStateAndStillRecommends()
    {
        var vm = await CreateAsync(build: null, test: null);
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);

        await vm.ArriveAsync();

        Assert.False(vm.HasChecks);
        Assert.Empty(_runner.CommandsRun);
        Assert.NotNull(vm.Outcome);
    }

    [Fact]
    public async Task ATimedOutCheck_IsReportedAsAFailure()
    {
        var vm = await CreateAsync(test: null);
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        _runner.ThrowOperationCanceledOnNextRun = true;

        await vm.ArriveAsync();

        Assert.Equal(CheckState.TimedOut, vm.Checks[0].State);
        Assert.Equal(FlowOutcome.FixAndReimplement, vm.Outcome);
    }

    [Fact]
    public void ParseAdditionalChecks_ReadsNamedAndBareLines()
    {
        var checks = TestViewModel.ParseAdditionalChecks("Lint: npm run lint\n\n# comment\nmake check\n");

        Assert.Equal([new FlowCheck("Lint", "npm run lint"), new FlowCheck("make check", "make check")], checks);
    }
}
