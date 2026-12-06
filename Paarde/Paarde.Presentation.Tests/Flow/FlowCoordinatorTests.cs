using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

public class FlowCoordinatorTests
{
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeFlowPageAdapterFactory _adapters = new();

    private FlowCoordinator Create() => new(_navigation, _workingDirectory, _settings, _dispatcher, _adapters);

    [Fact]
    public void WithoutAFolder_LaterStepsAreBlockedAndNavigationIsRefused()
    {
        var coordinator = Create();

        Assert.Equal(StepState.Blocked, coordinator.GetStepState(FlowStep.Spec));
        Assert.Equal("Open a folder first.", coordinator.GetBlockedReason(FlowStep.Test));
        Assert.False(coordinator.GoTo(FlowStep.Spec));
        Assert.Equal(0, _navigation.NavigateToCallCount);
    }

    [Fact]
    public void OpeningAFolder_MarksFolderDoneAndUnblocksTheRest()
    {
        var coordinator = Create();

        _workingDirectory.SetCurrent("/repo");

        Assert.Equal("/repo", coordinator.WorkingDirectoryPath);
        Assert.True(coordinator.IsStepDone(FlowStep.Folder));
        Assert.Equal(StepState.Upcoming, coordinator.GetStepState(FlowStep.Spec));
    }

    [Fact]
    public void GoNext_NavigatesToTheNextStepsPageAndMarksTheCurrentOneDone()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.GoTo(FlowStep.Spec);

        Assert.True(coordinator.GoNext());

        Assert.Equal(typeof(PromptViewModel).FullName, _navigation.LastPageKey);
        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
        Assert.True(coordinator.IsStepDone(FlowStep.Spec));
        Assert.Equal(FlowEntryReason.Next, coordinator.LastEntryReason);
    }

    [Fact]
    public void GoBack_DoesNotMarkAnythingDone()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.GoTo(FlowStep.Test);

        coordinator.GoBack();

        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
        Assert.False(coordinator.IsStepDone(FlowStep.Test));
        Assert.Equal(typeof(PromptViewModel).FullName, _navigation.LastPageKey);
    }

    [Fact]
    public void StartNextRun_IncrementsRunAndReopensImplementThroughGit()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.GoTo(FlowStep.Spec);
        coordinator.GoNext();
        coordinator.GoNext();

        coordinator.StartNextRun(FlowEntryReason.Fix);

        Assert.Equal(2, coordinator.RunNumber);
        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
        Assert.True(coordinator.IsStepDone(FlowStep.Spec));
        Assert.False(coordinator.IsStepDone(FlowStep.Implement));
        Assert.Equal(FlowEntryReason.Fix, coordinator.LastEntryReason);
    }

    [Fact]
    public void ReworkSpec_ReturnsToSpecAndClearsItsCompletion()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.GoTo(FlowStep.Spec);
        coordinator.GoNext();

        coordinator.ReworkSpec();

        Assert.Equal(FlowStep.Spec, coordinator.CurrentStep);
        Assert.False(coordinator.IsStepDone(FlowStep.Spec));
        Assert.Equal(FlowEntryReason.Rework, coordinator.LastEntryReason);
        Assert.Equal(typeof(SpecTodoViewModel).FullName, _navigation.LastPageKey);
    }

    [Fact]
    public void FinishThenStartNewFlow_ResetsToRunOneOnSpec()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.StartNextRun(FlowEntryReason.Next);
        coordinator.FinishFlow();
        Assert.Equal(FlowStep.Done, coordinator.CurrentStep);

        coordinator.StartNewFlow();

        Assert.Equal(1, coordinator.RunNumber);
        Assert.Equal(FlowStep.Spec, coordinator.CurrentStep);
        Assert.True(coordinator.IsStepDone(FlowStep.Folder));
        Assert.False(coordinator.IsStepDone(FlowStep.Implement));
    }

    [Fact]
    public async Task AutoAdvance_IsOffByDefaultOutsideFlowWizardMode()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();

        Assert.False(await coordinator.AutoAdvanceAsync(FlowStep.Test, FlowEntryReason.AfterApply, "moved"));
        Assert.Equal(0, _navigation.NavigateToCallCount);
    }

    [Fact]
    public async Task AutoAdvance_NavigatesShowsANoticeAndUndoGoesBack()
    {
        _workingDirectory.SetCurrent("/repo");
        await _settings.SaveSettingAsync(FlowSettingsKeys.AutoAdvance, true);
        var coordinator = Create();
        var review = new object();
        _adapters.Pages[review] = new StubPage(FlowStep.Implement);
        coordinator.SetActivePage(review);

        Assert.True(await coordinator.AutoAdvanceAsync(FlowStep.Test, FlowEntryReason.AfterApply, "Moved to Test."));

        Assert.Equal(FlowStep.Test, coordinator.CurrentStep);
        Assert.Equal("Moved to Test.", coordinator.AutoAdvanceNotice);
        Assert.Equal(typeof(TestViewModel).FullName, _navigation.LastPageKey);

        coordinator.UndoAutoAdvance();

        Assert.Null(coordinator.AutoAdvanceNotice);
        Assert.Equal(typeof(object).FullName, _navigation.LastPageKey);
        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
    }

    [Fact]
    public async Task AutoAdvanceNotice_ClearsWhenItsTimerTicks()
    {
        _workingDirectory.SetCurrent("/repo");
        await _settings.SaveSettingAsync(FlowSettingsKeys.AutoAdvance, true);
        var coordinator = Create();
        await coordinator.AutoAdvanceAsync(FlowStep.Test, FlowEntryReason.AfterApply, "Moved.");

        _dispatcher.CreatedTimers.Single().Tick();

        Assert.Null(coordinator.AutoAdvanceNotice);
    }

    [Fact]
    public void SetActivePage_UsesTheAdapterAndFollowsItsStep()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var compose = new object();
        var page = new StubPage(FlowStep.Implement);
        _adapters.Pages[compose] = page;

        coordinator.SetActivePage(compose);

        Assert.Same(page, coordinator.ActivePage);
        Assert.Equal(FlowStep.Implement, coordinator.CurrentStep);
        Assert.Equal(StepState.Current, coordinator.GetStepState(FlowStep.Implement));

        coordinator.SetActivePage(new object());

        Assert.Null(coordinator.ActivePage);
    }

    [Fact]
    public void ChangingFolder_ResetsTheFlow()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.StartNextRun(FlowEntryReason.Next);
        coordinator.CompleteStep(FlowStep.Spec);

        _workingDirectory.SetCurrent("/other");

        Assert.Equal(1, coordinator.RunNumber);
        Assert.False(coordinator.IsStepDone(FlowStep.Spec));
        Assert.True(coordinator.IsStepDone(FlowStep.Folder));
    }

    [Fact]
    public void Footer_ShowsThePagesPrimaryAndDefaultBack()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var footer = new FlowFooterViewModel(coordinator);
        var vm = new object();
        var page = new StubPage(FlowStep.Test) { FlowPrimaryLabel = "Run checks" };
        _adapters.Pages[vm] = page;

        coordinator.SetActivePage(vm);

        Assert.True(footer.IsVisible);
        Assert.Equal("Run checks", footer.PrimaryLabel);
        Assert.Equal("← Back: Implement", footer.BackLabel);
        Assert.Equal("Step 4 of 5 · Test", footer.StepText);

        page.FlowPrimaryLabel = "Next: Commit in Git →";

        Assert.Equal("Next: Commit in Git →", footer.PrimaryLabel);
    }

    [Fact]
    public void Guide_ShowsStepTitleAndDefaultInstruction_HiddenWithoutAFlowPage()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator);
        Assert.False(guide.IsVisible);

        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Test);
        coordinator.SetActivePage(vm);

        Assert.True(guide.IsVisible);
        Assert.Equal("Step 4 of 5 · Test", guide.Title);
        Assert.Equal(FlowGuidance.DefaultInstruction(FlowStep.Test), guide.Instruction);
        Assert.False(guide.HasSubSteps);

        coordinator.SetActivePage(new object());
        Assert.False(guide.IsVisible);
    }

    [Fact]
    public void Guide_FollowsThePagesInstructionAndSubSteps()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator);
        var vm = new object();
        var page = new StubPage(FlowStep.Implement) { FlowInstruction = "Type it.", FlowSubSteps = FlowGuidance.ImplementSubSteps(0) };
        _adapters.Pages[vm] = page;
        coordinator.SetActivePage(vm);

        Assert.Equal("Type it.", guide.Instruction);
        Assert.True(guide.HasSubSteps);
        Assert.Equal(3, guide.SubSteps.Count);
        Assert.True(guide.SubSteps[0].IsCurrent);

        page.FlowInstruction = "Click Run agent.";
        page.FlowSubSteps = FlowGuidance.ImplementSubSteps(1);

        Assert.Equal("Click Run agent.", guide.Instruction);
        Assert.True(guide.SubSteps[0].IsDone);
        Assert.Equal("✓", guide.SubSteps[0].Marker);
        Assert.True(guide.SubSteps[1].IsCurrent);
        Assert.Equal("3", guide.SubSteps[2].Marker);
    }

    [Fact]
    public void StartFlow_ShownOnToolsPages_GoesToFolderWhenNoneIsOpen()
    {
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator);

        Assert.True(guide.ShowStartFlow);
        Assert.Equal("Start the flow", guide.StartFlowLabel);

        guide.StartFlowCommand.Execute(null);
        Assert.Equal(FlowStep.Folder, coordinator.CurrentStep);

        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Folder);
        coordinator.SetActivePage(vm);
        Assert.False(guide.ShowStartFlow);
    }

    [Theory]
    [InlineData(0, "Current,Upcoming,Upcoming")]
    [InlineData(2, "Done,Done,Current")]
    [InlineData(3, "Done,Done,Done")]
    public void ImplementSubSteps_MarkStagesBeforeCurrentAsDone(int current, string expected)
    {
        var states = string.Join(",", FlowGuidance.ImplementSubSteps(current).Select(s => s.State));
        Assert.Equal(expected, states);
    }

    [Fact]
    public void FooterNextStepShortcut_OnlyRunsNavigationOnlyPrimaries()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var footer = new FlowFooterViewModel(coordinator);
        var runs = 0;
        var vm = new object();
        var page = new StubPage(FlowStep.Implement) { FlowPrimaryLabel = "Apply", FlowPrimaryCommand = new RelayCommand(() => runs++) };
        _adapters.Pages[vm] = page;
        coordinator.SetActivePage(vm);

        footer.NextStepCommand.Execute(null);
        Assert.Equal(0, runs);

        page.FlowPrimaryIsNavigationOnly = true;
        footer.NextStepCommand.Execute(null);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void Rail_ListsFiveStepsAndMarksTheCurrentOne()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var rail = new FlowRailViewModel(coordinator);
        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Spec);

        coordinator.SetActivePage(vm);

        Assert.True(rail.IsVisible);
        Assert.Equal(5, rail.Steps.Count);
        Assert.True(rail.Steps[0].IsDone);
        Assert.True(rail.Steps[1].IsCurrent);
        Assert.Equal("repo", rail.ContextText);
    }

    private sealed class StubPage(FlowStep step) : IFlowStepPage
    {
        private string _label = string.Empty;
        private bool _navigationOnly;

        public event PropertyChangedEventHandler? PropertyChanged;

        public FlowStep FlowStep { get; } = step;

        private string? _instruction;
        private IReadOnlyList<FlowSubStep>? _subSteps;

        public string? FlowInstruction
        {
            get => _instruction;
            set
            {
                _instruction = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowInstruction)));
            }
        }

        public IReadOnlyList<FlowSubStep>? FlowSubSteps
        {
            get => _subSteps;
            set
            {
                _subSteps = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowSubSteps)));
            }
        }

        public string FlowPrimaryLabel
        {
            get => _label;
            set
            {
                _label = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowPrimaryLabel)));
            }
        }

        public ICommand? FlowPrimaryCommand { get; set; }

        public bool FlowPrimaryIsNavigationOnly
        {
            get => _navigationOnly;
            set
            {
                _navigationOnly = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowPrimaryIsNavigationOnly)));
            }
        }

        public string? FlowStatus { get; set; }
    }
}
