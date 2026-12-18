using Microsoft.Extensions.Time.Testing;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Core.Specs;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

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
    private readonly FakePromptResultStore _results = new();
    private readonly FlowCoordinator _coordinator;

    public TestViewModelTests()
    {
        _workingDirectory.SetCurrent("/repo");
        _coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
    }

    private async Task<TestViewModel> CreateAsync(string? build = "dotnet build", string? test = "dotnet test", VerifySpecViewModel? verify = null)
    {
        if (build != null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, build);
        }

        if (test != null)
        {
            await _settings.SaveSettingAsync(BuildTestSettingsKeys.TestCommand, test);
        }

        return new TestViewModel(_coordinator, _runner, _settings, _spec, _launcher, _dialogs, _navigation, _results, time: _time, verify: verify);
    }

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task LastCheckRun_RecordsEachRunsTimeAndCounts()
    {
        var vm = await CreateAsync();
        await vm.LoadChecksAsync();
        Assert.Null(vm.LastCheckRun);
        var raised = 0;
        vm.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(TestViewModel.LastCheckRun) ? 1 : 0;

        _runner.ResultsToReturn.Enqueue(Ok());
        _runner.ResultsToReturn.Enqueue(Ok());
        await vm.RunChecksCommand.ExecuteAsync(null);
        Assert.Equal(new CheckRunSummary(_time.GetUtcNow(), true, 2, 2), vm.LastCheckRun);

        _time.Advance(TimeSpan.FromMinutes(5));
        _runner.ResultsToReturn.Enqueue(Ok());
        _runner.ResultsToReturn.Enqueue(Fail("1 failed"));
        await vm.RunChecksCommand.ExecuteAsync(null);
        Assert.Equal(new CheckRunSummary(_time.GetUtcNow(), false, 1, 2), vm.LastCheckRun);
        Assert.Equal(2, raised);
    }

    // specs/spec-closed-loop T25: the Verify card reads the Test step's last check run.
    [Fact]
    public async Task LastCheckRun_IsPassedToTheVerifyCard()
    {
        var trace = new TraceViewModel(new TraceViewModelTests.FakeMentionIndex(), new TraceViewModelTests.FakeTraceStore(), new FakeUiDispatcher());
        var verify = new VerifySpecViewModel(trace, new VerifySpecViewModelTests.FakeVerifyAgent());
        var vm = await CreateAsync(verify: verify);
        await vm.LoadChecksAsync();
        _runner.ResultsToReturn.Enqueue(Ok());
        _runner.ResultsToReturn.Enqueue(Fail("1 failed"));

        await vm.RunChecksCommand.ExecuteAsync(null);

        Assert.Same(verify, vm.Verify);
        Assert.Equal(new CheckRunSummary(_time.GetUtcNow(), false, 1, 2), verify.CheckRun);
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
        Assert.Equal("Save my work →", vm.FlowPrimaryLabel);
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
        Assert.Equal("Build the next task →", vm.FlowPrimaryLabel);
        Assert.True(vm.HasOpenItems);
        Assert.Equal("Save this task →", vm.OtherOptions[0].Label);

        vm.FlowPrimaryCommand!.Execute(null);

        // One task per run: an empty request, so the Build step loads the next task itself.
        Assert.Equal(string.Empty, Assert.Single(_launcher.Requests).PromptText);
        Assert.Equal(2, _coordinator.RunNumber);
        Assert.Equal(FlowStep.Implement, _coordinator.CurrentStep);
    }

    [Fact]
    public async Task SavingAPassingTask_WithMoreTasksOpen_DoesNotAsk()
    {
        var vm = await CreateAsync();
        _spec.Open.Add("Add the widget");
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        await vm.ArriveAsync();

        await vm.ContinueToGitCommand.ExecuteAsync(null);

        Assert.Equal(0, _dialogs.ConfirmCallCount);
        Assert.Equal(FlowStep.Git, _coordinator.CurrentStep);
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

    [Fact]
    public async Task InlineSetup_SavesTheCommandsAndRunsThem()
    {
        var vm = await CreateAsync(build: null, test: null);
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.User);
        await vm.ArriveAsync();

        Assert.True(vm.ShowSetup);
        Assert.Contains("Type the commands", vm.SetupHint);
        Assert.False(vm.SaveChecksCommand.CanExecute(null));

        vm.UseSuggestionCommand.Execute(null);
        vm.UseSuggestionCommand.Execute(new SuggestedChecks("Go", "go build ./...", "go test ./..."));
        Assert.Equal("go build ./...", vm.SetupBuildCommand);
        Assert.True(vm.SaveChecksCommand.CanExecute(null));

        _runner.ResultsToReturn.Enqueue(Ok());
        _runner.ResultsToReturn.Enqueue(Ok());
        await vm.SaveChecksCommand.ExecuteAsync(null);

        Assert.Equal("go build ./...", await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand));
        Assert.True(vm.HasChecks);
        Assert.False(vm.ShowSetup);
        Assert.Equal(["go build ./...", "go test ./..."], _runner.CommandsRun);
    }

    // specs/ease-of-use T19 (R5.3): an unrecognized project says so, and the primary skips checks
    // until a command is typed.
    [Fact]
    public async Task UnrecognizedProject_OffersSkipChecks_UntilACommandIsTyped()
    {
        var vm = await CreateAsync(build: null, test: null);
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.User);
        await vm.ArriveAsync();

        Assert.True(vm.IsUnrecognized);
        Assert.Equal(TestViewModel.UnrecognizedText, vm.SetupHint);
        Assert.Equal("Skip checks →", vm.FlowPrimaryLabel);
        Assert.Same(vm.SkipChecksCommand, vm.FlowPrimaryCommand);
        Assert.False(vm.HasOtherOptions);

        vm.SetupTestCommand = "make test";
        Assert.Equal("Save and run checks", vm.FlowPrimaryLabel);
        Assert.Same(vm.SaveChecksCommand, vm.FlowPrimaryCommand);

        vm.SetupTestCommand = " ";
        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Equal(FlowStep.Git, _coordinator.CurrentStep);
        Assert.Empty(_runner.CommandsRun);
        Assert.Contains("nothing was tested", vm.Timeline[0]);
        Assert.Equal(0, _dialogs.ConfirmCallCount);
    }

    [Fact]
    public async Task OtherOptions_ToggleAndConfigure()
    {
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.Next);
        _runner.ResultsToReturn.Enqueue(Fail("error CS1002: ; expected"));
        await vm.ArriveAsync();

        Assert.True(vm.HasOtherOptions);
        Assert.Contains(vm.OtherOptions, o => o.Label == "The spec is wrong");
        Assert.Contains(vm.OtherOptions, o => o.Label == "Save my work anyway");
        Assert.False(vm.CancelChecksCommand.CanExecute(null));

        vm.ToggleOtherOptionsCommand.Execute(null);
        Assert.True(vm.ShowOtherOptions);

        vm.ConfigureChecksCommand.Execute(null);
        Assert.Equal(typeof(SettingsViewModel).FullName, _navigation.LastPageKey);

        vm.OpenSpecCommand.Execute(null);
        Assert.Equal(FlowStep.Spec, _coordinator.CurrentStep);
        vm.OnNavigatedFrom();
    }

    [Theory]
    [InlineData(CheckState.Passed, "✓", "Passed")]
    [InlineData(CheckState.Failed, "✗", "Failed")]
    [InlineData(CheckState.TimedOut, "✗", "Timed out")]
    [InlineData(CheckState.Cancelled, "⊘", "Cancelled")]
    [InlineData(CheckState.Running, "…", "Running")]
    [InlineData(CheckState.Skipped, "–", "Skipped")]
    [InlineData(CheckState.Pending, "○", "Pending")]
    public void CheckRow_ShowsItsState(CheckState state, string glyph, string text)
    {
        var row = new CheckRowViewModel(new FlowCheck("Build", "dotnet build"));

        row.SetState(state);

        Assert.Equal(glyph, row.Glyph);
        Assert.Equal(text, row.StateText);
        Assert.Equal(state == CheckState.Running, row.IsActive);
        Assert.Equal("Build", row.Name);
        Assert.Equal("dotnet build", row.Command);
    }

    [Fact]
    public void CheckRow_FailureWithoutOutput_ExplainsTheExitCode()
    {
        var row = new CheckRowViewModel(new FlowCheck("Test", "dotnet test"));

        row.SetResult(new CommandResult(3, string.Empty, string.Empty, TimeSpan.FromMilliseconds(200)));

        Assert.True(row.IsFailed);
        Assert.True(row.IsExpanded);
        Assert.Equal("<1s", row.DurationText);
        Assert.Equal("Exited with code 3 and no output.", row.Excerpt);
        Assert.True(row.HasExcerpt);

        row.Reset();

        Assert.Equal(CheckState.Pending, row.State);
        Assert.False(row.HasExcerpt);
        Assert.False(row.IsExpanded);
    }

    // specs/sdd-workflow T21 (R6.3–R6.6): the agent's completedTasks, confirmed on Test.
    private void AddTasks(params string[] ids)
    {
        foreach (var id in ids)
        {
            _spec.Tasks.Add(new BuildTask(id, $"Task {id}", id == "T1" ? ["R1.1"] : []));
            _spec.Open.Add($"Task {id}");
        }
    }

    [Fact]
    public async Task Claims_ArePreCheckedAndMarkDoneTicksTheConfirmedOnes()
    {
        AddTasks("T1", "T2", "T3");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T1", "t2", "T9"]);
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);

        await vm.ArriveAsync();

        Assert.Equal(["T1", "T2"], vm.Claims.Claims.Select(c => c.Id));
        Assert.All(vm.Claims.Claims, c => Assert.True(c.IsConfirmed));
        Assert.Equal("R1.1", vm.Claims.Claims[0].CoversText);
        Assert.True(vm.Claims.Claims[0].HasCovers);
        Assert.Equal("Task T1", vm.Claims.Claims[0].Title);
        Assert.True(vm.Claims.IsPending);
        Assert.True(vm.Claims.ShowCard);
        Assert.False(vm.Claims.ShowChecksFailedWarning);
        Assert.Equal("Mark 2 tasks done", vm.FlowPrimaryLabel);
        Assert.False(vm.FlowPrimaryIsKeyboardSafe); // specs/ease-of-use R8.1
        Assert.Equal("The agent says it finished 2 tasks.", vm.FlowInstruction);
        Assert.Contains(vm.OtherOptions, o => o.Label == "Don't mark them");

        vm.Claims.Claims[1].IsConfirmed = false;

        Assert.Equal("Mark 1 task done", vm.FlowPrimaryLabel);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.Equal(["T1"], _spec.MarkedDone);
        Assert.True(vm.Claims.IsResolved);
        Assert.False(vm.Claims.IsPending);
        Assert.Equal("Marked 1 task done.", vm.Claims.ResultText);
        Assert.True(vm.Claims.ShowCard);
        Assert.Equal(FlowOutcome.NextRun, vm.Outcome);
        Assert.Equal("Build the next task →", vm.FlowPrimaryLabel);
        Assert.Equal(2, vm.OpenItems.Count);
    }

    [Fact]
    public async Task Claims_MarkingEverythingDone_RecommendsSave()
    {
        AddTasks("T1");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T1"]);
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);
        await vm.ArriveAsync();

        await vm.Claims.MarkDoneCommand.ExecuteAsync(null);

        Assert.Equal(FlowOutcome.ContinueToGit, vm.Outcome);
        Assert.Equal("Save my work →", vm.FlowPrimaryLabel);
    }

    [Fact]
    public async Task Claims_UntickingAll_OffersToLeaveThemOpen()
    {
        AddTasks("T1");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T1"]);
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);
        await vm.ArriveAsync();

        vm.Claims.Claims[0].IsConfirmed = false;

        Assert.Equal("Leave them open", vm.FlowPrimaryLabel);
        Assert.False(vm.FlowPrimaryIsKeyboardSafe);
        Assert.Equal("Mark done", vm.Claims.MarkDoneLabel);
        Assert.False(vm.Claims.MarkDoneCommand.CanExecute(null));

        vm.FlowPrimaryCommand!.Execute(null);

        Assert.Empty(_spec.MarkedDone);
        Assert.Equal("Left the task list as it was.", vm.Claims.ResultText);
        Assert.Equal(FlowOutcome.NextRun, vm.Outcome);

        // Coming back to Test with the same result doesn't ask again.
        await vm.ArriveAsync();

        Assert.False(vm.Claims.IsPending);
    }

    [Fact]
    public async Task Claims_WithFailedChecks_StillAllowMarkDoneWithAWarning()
    {
        AddTasks("T1");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T1"]);
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);
        _runner.ResultsToReturn.Enqueue(Fail("error"));

        await vm.ArriveAsync();

        Assert.True(vm.Claims.ShowChecksFailedWarning);
        Assert.Equal("Mark 1 task done", vm.FlowPrimaryLabel);
        Assert.Equal("1 check failed. The agent says it finished 1 task.", vm.FlowInstruction);
        Assert.Equal(CompletionClaimsViewModel.ChecksFailedWarning, vm.FlowHelp);

        vm.Claims.DismissCommand.Execute(null);

        Assert.Equal("Fix it →", vm.FlowPrimaryLabel);
    }

    [Fact]
    public async Task Claims_ThatNameNoOpenTask_AreNotShown()
    {
        AddTasks("T1");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T7"]);
        var vm = await CreateAsync();
        _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);

        await vm.ArriveAsync();

        Assert.Empty(vm.Claims.Claims);
        Assert.False(vm.Claims.ShowCard);
        Assert.Equal("Build the next task →", vm.FlowPrimaryLabel);
    }

    [Fact]
    public async Task Claims_WhenTheTaskListCantBeTicked_SaysSo()
    {
        AddTasks("T1");
        _results.SetResult("Done.", [], "/repo", completedTasks: ["T1"]);
        var vm = await CreateAsync();
        await vm.ArriveAsync();
        _spec.Tasks.Clear();

        await vm.Claims.MarkDoneCommand.ExecuteAsync(null);

        Assert.Equal("Couldn't tick them in the task list. Tick them on the Spec step instead.", vm.Claims.ResultText);
    }
}
