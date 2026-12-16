using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Core.Models;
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
        Assert.Equal("Open a project first.", coordinator.GetBlockedReason(FlowStep.Test));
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

        Assert.Equal(typeof(BuildStepViewModel).FullName, _navigation.LastPageKey);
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
        Assert.Equal(typeof(BuildStepViewModel).FullName, _navigation.LastPageKey);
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
        Assert.Equal(typeof(SpecStepViewModel).FullName, _navigation.LastPageKey);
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
        Assert.Equal("← Build", footer.BackLabel);

        page.FlowPrimaryLabel = "Next: Commit in Git →";

        Assert.Equal("Next: Commit in Git →", footer.PrimaryLabel);
    }

    // specs/ease-of-use R9.4: a primary with a label but no command shows as disabled.
    [Fact]
    public void Footer_PrimaryWithoutACommand_IsDisabled()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var footer = new FlowFooterViewModel(coordinator);
        var vm = new object();
        var page = new StubPage(FlowStep.Spec) { FlowPrimaryLabel = "Approve the tasks ✓" };
        _adapters.Pages[vm] = page;

        coordinator.SetActivePage(vm);

        Assert.True(footer.HasPrimary);
        Assert.False(footer.IsPrimaryEnabled);

        page.FlowPrimaryCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
        page.FlowPrimaryLabel = "Open the design →";

        Assert.True(footer.IsPrimaryEnabled);
    }

    [Fact]
    public void Guide_ShowsStepLabelAndDefaultHeadline_HiddenWithoutAFlowPage()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        Assert.False(guide.IsVisible);
        Assert.True(guide.IsNotInFlow);

        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Test);
        coordinator.SetActivePage(vm);

        Assert.True(guide.IsVisible);
        Assert.False(guide.IsNotInFlow);
        Assert.Equal("Test", guide.StepLabel);
        Assert.Equal(FlowGuidance.DefaultInstruction(FlowStep.Test), guide.Headline);
        Assert.False(guide.HasHelpText);

        coordinator.SetActivePage(new object());
        Assert.False(guide.IsVisible);
    }

    // specs/passenger-style-shell R5.5
    [Fact]
    public void Guide_StepLabel_AddsThePagesLocation()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        var vm = new object();
        var page = new StubPage(FlowStep.Spec);
        _adapters.Pages[vm] = page;
        coordinator.SetActivePage(vm);
        Assert.Equal("Spec", guide.StepLabel);

        page.FlowLocation = "Tasks";

        Assert.Equal("Spec › Tasks", guide.StepLabel);
    }

    [Fact]
    public void Guide_FollowsThePagesInstructionAndHelp()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        var vm = new object();
        var page = new StubPage(FlowStep.Implement) { FlowInstruction = "Type it.", FlowHelp = "Then run it." };
        _adapters.Pages[vm] = page;
        coordinator.SetActivePage(vm);

        Assert.Equal("Type it.", guide.Headline);
        Assert.Equal("Then run it.", guide.HelpText);
        Assert.True(guide.HasHelpText);

        page.FlowInstruction = "Click Run agent.";

        Assert.Equal("Click Run agent.", guide.Headline);
    }

    [Fact]
    public void Guide_ShowsTheRoundAfterALoopBack()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        Assert.False(guide.HasRoundText);

        coordinator.StartNextRun(FlowEntryReason.Fix, "fixing 2 failed checks");

        Assert.True(guide.HasRoundText);
        Assert.Equal("Round 2: fixing 2 failed checks", guide.RoundText);
    }

    // specs/sdd-workflow R8.3: tools pages show "← Back to <step>".
    [Fact]
    public void BackToFlow_ShownOnToolsPages_GoesToProjectWhenNoneIsOpen()
    {
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);

        Assert.True(guide.ShowBackToFlow);
        Assert.Equal("← Back to Project", guide.BackToFlowLabel);

        guide.BackToFlowCommand.Execute(null);
        Assert.Equal(FlowStep.Folder, coordinator.CurrentStep);
        Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Folder), _navigation.LastPageKey);

        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Folder);
        coordinator.SetActivePage(vm);
        Assert.False(guide.ShowBackToFlow);
    }

    [Fact]
    public void BackToFlow_ReturnsToTheStepYouLeft()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Implement);
        coordinator.SetActivePage(vm);

        guide.OpenToolCommand.Execute(typeof(ExplorerViewModel).FullName);
        coordinator.SetActivePage(new ExplorerLikePage());

        Assert.Equal(typeof(ExplorerViewModel).FullName, _navigation.LastPageKey);
        Assert.Equal("← Back to Build", guide.BackToFlowLabel);
        guide.BackToFlowCommand.Execute(null);
        Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Implement), _navigation.LastPageKey);
    }

    [Fact]
    public void BackToFlow_AfterAFinishedFlow_GoesToSave()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        coordinator.FinishFlow();
        var guide = new FlowGuideViewModel(coordinator, _navigation);

        Assert.Equal("← Back to Save", guide.BackToFlowLabel);
        guide.BackToFlowCommand.Execute(null);
        Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Git), _navigation.LastPageKey);
    }

    [Fact]
    public void OpenTool_IgnoresAnEmptyKey()
    {
        var guide = new FlowGuideViewModel(Create(), _navigation);

        guide.OpenToolCommand.Execute(" ");

        Assert.Equal(0, _navigation.NavigateToCallCount);
    }

    // R8.5: the Build/Run toolbar and Output dock show on tools pages and the Test step only.
    [Theory]
    [InlineData(FlowStep.Folder, false)]
    [InlineData(FlowStep.Spec, false)]
    [InlineData(FlowStep.Implement, false)]
    [InlineData(FlowStep.Test, true)]
    [InlineData(FlowStep.Git, false)]
    public void ShowRunTools_OnlyOnToolsPagesAndTest(FlowStep step, bool expected)
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        Assert.True(guide.ShowRunTools);

        var vm = new object();
        _adapters.Pages[vm] = new StubPage(step);
        coordinator.SetActivePage(vm);

        Assert.Equal(expected, guide.ShowRunTools);
    }

    // specs/ease-of-use T19 (R5.2): on the Test step the run strip waits for a run configuration.
    [Fact]
    public void ShowRunTools_OnTheTestStep_NeedsARunConfiguration()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var provider = new RunConfigurationsProvider(_settings, new FakeProjectTypeDetector(), new FakeRunConfigurationDetector());
        var runPanel = new RunPanelViewModel(provider, new FakeBuildTestRunner(), new FakePtyProcessManager(), _settings,
            new FakeWorkingDirectoryContext(), new FakeUiDispatcher());
        var guide = new FlowGuideViewModel(coordinator, _navigation, runPanel: runPanel);
        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Test);
        coordinator.SetActivePage(vm);

        Assert.False(guide.ShowRunTools);

        runPanel.Configurations.Add(new RunConfiguration("1", "App", "csharp", "/repo", "App.csproj", "dotnet build", "dotnet run", true));

        Assert.True(guide.ShowRunTools);
    }

    // R8.1: where Paarde opens.
    [Theory]
    [InlineData(null, true, FlowStep.Folder)]
    [InlineData("  ", true, FlowStep.Folder)]
    [InlineData("/repo", false, FlowStep.Folder)]
    [InlineData("/repo", true, FlowStep.Spec)]
    public void StartupStep_IsSpecOnlyWhenTheSavedFolderExists(string? folder, bool exists, FlowStep expected) =>
        Assert.Equal(expected, FlowCoordinator.StartupStep(folder, _ => exists));

    [Fact]
    public async Task ResumeAsync_OpensSpecForASavedFolderOnDisk()
    {
        var folder = Directory.CreateTempSubdirectory("PaardeResume_").FullName;
        try
        {
            await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, folder);
            var coordinator = Create();

            await coordinator.ResumeAsync();

            Assert.Equal(folder, coordinator.WorkingDirectoryPath);
            Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Spec), _navigation.LastPageKey);
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Fact]
    public async Task ResumeAsync_OpensProjectWhenTheSavedFolderIsGone()
    {
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, "/no/such/paarde/folder");
        var coordinator = Create();

        await coordinator.ResumeAsync();

        Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Folder), _navigation.LastPageKey);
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

    // specs/ease-of-use R8.1: Ctrl+Enter runs the primary only when the page marks it safe.
    [Fact]
    public void FooterKeyboardShortcut_OnlyRunsKeyboardSafePrimaries()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var footer = new FlowFooterViewModel(coordinator);
        var runs = 0;
        var vm = new object();
        var page = new StubPage(FlowStep.Implement) { FlowPrimaryLabel = "Apply 1 change", FlowPrimaryCommand = new RelayCommand(() => runs++) };
        _adapters.Pages[vm] = page;
        coordinator.SetActivePage(vm);

        footer.RunPrimaryFromKeyboardCommand.Execute(null);
        Assert.Equal(0, runs);
        Assert.False(footer.IsPrimaryKeyboardSafe);

        page.FlowPrimaryLabel = "Run agent";
        page.FlowPrimaryIsKeyboardSafe = true;
        Assert.True(footer.IsPrimaryKeyboardSafe);
        Assert.Equal("Ctrl+Enter", footer.PrimaryToolTip);
        footer.RunPrimaryFromKeyboardCommand.Execute(null);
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

    // specs/ease-of-use R6.3: the project name's tooltip adds this session's agent cost.
    [Fact]
    public void Rail_ToolTipAddsTheProjectCost()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var ledger = new AgentCostLedger();
        var rail = new FlowRailViewModel(coordinator, ledger);
        Assert.Equal("/repo", rail.ContextToolTip);

        ledger.Add("/repo", null, new LlmRunResult { Success = true, TotalCostUsd = 0.25, InputTokens = 1200, OutputTokens = 300 });

        Assert.Equal("/repo\nThis session: 1 agent run · $0.25 · 1.2k in / 300 out", rail.ContextToolTip);
    }

    // specs/sdd-workflow T30 (R9.4): the Spec step's progress shows under Spec on the rail only.
    [Fact]
    public void Rail_ShowsSpecProgressUnderSpec()
    {
        var coordinator = Create();
        var rail = new FlowRailViewModel(coordinator);
        var changes = 0;
        coordinator.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(FlowCoordinator.SpecProgress) ? 1 : 0;

        coordinator.SetSpecProgress("Design · 2/3");
        coordinator.SetSpecProgress("Design · 2/3");

        Assert.Equal(1, changes);
        Assert.Equal("Design · 2/3", rail.Steps[1].SubText);
        Assert.True(rail.Steps[1].HasSubText);
        Assert.All(rail.Steps.Where(s => s.Step != FlowStep.Spec), s => Assert.False(s.HasSubText));

        coordinator.SetSpecProgress(null);
        Assert.False(rail.Steps[1].HasSubText);
    }

    // specs/ease-of-use T8 (R4.1, R4.4): Build waits on the spec. Clickable, muted, with the reason;
    // Test and Save never wait.
    [Fact]
    public void Rail_BuildWaitsOnTheSpec_ButStaysClickable()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var rail = new FlowRailViewModel(coordinator);
        var build = rail.Steps[(int)FlowStep.Implement];

        coordinator.SetBuildWaitingReason("Approve the design first.");

        Assert.Equal(StepState.Waiting, coordinator.GetStepState(FlowStep.Implement));
        Assert.Null(coordinator.GetBlockedReason(FlowStep.Implement));
        Assert.True(build.IsWaiting);
        Assert.Equal("Build: approve the design first", build.ToolTip);
        Assert.Equal("◷", build.Marker);
        Assert.True(build.GoCommand.CanExecute(null));
        Assert.Equal(StepState.Upcoming, coordinator.GetStepState(FlowStep.Test));
        Assert.Equal(StepState.Upcoming, coordinator.GetStepState(FlowStep.Git));

        coordinator.SetBuildWaitingReason(null);
        Assert.False(build.IsWaiting);
        Assert.Equal("Go to Build", build.ToolTip);
        Assert.Equal("Go to Build (Alt+3)", build.ToolTipWithShortcut); // specs/ease-of-use R8.4
    }

    [Fact]
    public void Rail_WithoutAProject_BuildIsBlockedNotWaiting()
    {
        var coordinator = Create();

        coordinator.SetBuildWaitingReason("Choose or start a spec first.");

        Assert.Equal(StepState.Blocked, coordinator.GetStepState(FlowStep.Implement));
    }

    // T28 (R9.2): the header's "Why this step?" follows the page's step.
    [Fact]
    public void Guide_WhyText_FollowsTheStep()
    {
        _workingDirectory.SetCurrent("/repo");
        var coordinator = Create();
        var guide = new FlowGuideViewModel(coordinator, _navigation);
        var vm = new object();
        _adapters.Pages[vm] = new StubPage(FlowStep.Test);

        coordinator.SetActivePage(vm);

        Assert.Equal(FlowGuidance.Why(FlowStep.Test), guide.WhyText);

        coordinator.FinishFlow();
        Assert.Equal(FlowGuidance.Why(FlowStep.Done), guide.WhyText);
    }

    // T29 (R9.1): Save's Finish records the first finished spec; Tools ▸ Help shows the card again.
    [Fact]
    public async Task FinishFlow_RecordsTheFirstFinishedSpec()
    {
        Create().FinishFlow();

        Assert.True(await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.HasCompletedFirstSpec));
    }

    [Fact]
    public async Task ShowHelp_ShowsHowItWorksOnTheProjectStep()
    {
        var coordinator = Create();
        var howItWorks = new HowItWorksViewModel(_settings);
        await howItWorks.DismissCommand.ExecuteAsync(null);
        var guide = new FlowGuideViewModel(coordinator, _navigation, howItWorks);

        await guide.ShowHelpCommand.ExecuteAsync(null);

        Assert.True(howItWorks.IsVisible);
        Assert.Equal(FlowCoordinator.PageKeyFor(FlowStep.Folder), _navigation.LastPageKey);

        // Without the card (as in older tests) Help still goes to the Project step.
        await new FlowGuideViewModel(coordinator, _navigation).ShowHelpCommand.ExecuteAsync(null);
    }

    // A page the adapter factory doesn't know, i.e. a tools page.
    private sealed class ExplorerLikePage;

    private sealed class StubPage(FlowStep step) : IFlowStepPage
    {
        private string _label = string.Empty;
        private bool _navigationOnly;

        public event PropertyChangedEventHandler? PropertyChanged;

        public FlowStep FlowStep { get; } = step;

        private string? _instruction;
        private string? _help;

        public string? FlowInstruction
        {
            get => _instruction;
            set
            {
                _instruction = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowInstruction)));
            }
        }

        public string? FlowHelp
        {
            get => _help;
            set
            {
                _help = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowHelp)));
            }
        }

        private string? _location;

        public string? FlowLocation
        {
            get => _location;
            set
            {
                _location = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowLocation)));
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

        private bool? _keyboardSafe;

        public bool FlowPrimaryIsKeyboardSafe
        {
            get => _keyboardSafe ?? _navigationOnly;
            set
            {
                _keyboardSafe = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowPrimaryIsKeyboardSafe)));
            }
        }
    }
}
