using Paarde.Core.Flow;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Planning;

namespace Paarde.Presentation.Tests.Flow;

// The guided flow's Spec step (describe → draft, or pick → phases → approve → Build), the open spec's
// read-only flow views (SpecTodoViewModel.Flow) and the full editor's flow footer (SpecEditorFlowPage).
public class SpecStepViewModelTests : IDisposable
{
    private const string Spec =
        "# Demo\n" +
        "\n" +
        "## Tasks\n" +
        "\n" +
        "- [x] Parse the CSV\n" +
        "- [ ] Write the JSON\n" +
        "  - [ ] Pick columns\n" +
        "  - [x] Pretty print\n" +
        "- [ ] Add a --help flag\n";

    private readonly FakeLlmRunner _llm = new() { ResultToReturn = new() { Success = true, Output = "Here's the spec." } };
    private readonly FakePromptResultStore _results = new();
    private readonly FakeLocalSettingsService _settings = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeDialogService _dialog = new();
    private readonly string _root = Directory.CreateTempSubdirectory("PaardeSpecStep_").FullName;

    // A refresh the test started can still be reading a spec file when the test ends; Windows
    // won't delete an open file, so a leftover temp folder is fine rather than a failed test.
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private string WriteSpec(string name = "demo", string text = Spec)
    {
        var path = Path.Combine(_root, "specs", name, "tasks.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private sealed record Harness(SpecStepViewModel Sut, FlowCoordinator Coordinator, SpecTodoViewModel Spec, PromptViewModel Prompt, BuildStepViewModel Build);

    private async Task<Harness> CreateAsync(bool workingDirectory = true, SpecApprovalChecks? approvalChecks = null, bool withQuickRun = false, FakeAgentGate? gate = null, FakeReviewPolicyProvider? quickRunReview = null, bool opensLastSpec = true)
    {
        // The app's own setting (no spec opens by itself) unless a test asks for the old behaviour.
        var options = opensLastSpec ? null : Microsoft.Extensions.Options.Options.Create(new LocalSettingsOptions());
        SpecStepViewModel.SuggestDelay = TimeSpan.Zero;
        if (workingDirectory)
        {
            await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, _root);
        }

        var prompt = new PromptViewModel(_llm, _settings, new FakeFolderPickerService(), new FakeFilePickerService(), _results, new PromptTemplateProvider(), new FakeRunSessionStore(), new FakeCodebaseIndexService(), _workingDirectory, new FakeUiDispatcher());
        var tutorial = new TutorialViewModel(_results, new FakeApplyOrchestrationService(), new FakeApplyHistoryLog(), _dialog, _llm, new PromptTemplateProvider(), new FakeFileSavePickerService(), _settings, new FakeBuildTestRunner(), new FakeFileChangeApplyService());
        var spec = new SpecTodoViewModel(new FakeSpecFileService(), () => new FakeSpecFileWatcher(), _settings, _workingDirectory, new FakeFilePickerService(), new FakeFolderPickerService(), _dialog, _navigation, new FakeUiDispatcher(), options: options);
        var coordinator = new FlowCoordinator(_navigation, _workingDirectory, _settings, new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _navigator = new SpecStepNavigator(coordinator);
        var build = new BuildStepViewModel(coordinator, prompt, tutorial, spec, _results, specNavigator: _navigator);
        var quickRun = withQuickRun
            ? new QuickRunViewModel(coordinator, new PromptQuickRunAgent(prompt, _results), new FakeApplyOrchestrationService(), new FakeBuildTestRunner(), new FakeGitService(), _settings, quickRunReview)
            : null;
        var sut = new SpecStepViewModel(coordinator, spec, prompt, _results, build, _dialog, new FakeUiDispatcher(), () => new FakeSpecFolderWatcher(), _settings, approvalChecks, quickRun: quickRun, navigator: _navigator, agentGate: gate, options: options);
        if (workingDirectory)
        {
            _workingDirectory.SetCurrent(_root);
        }

        return new Harness(sut, coordinator, spec, prompt, build);
    }

    private SpecStepNavigator? _navigator;

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }
    }

    // specs/ease-of-use T9 (R4.2): "Open the design →" on a blocked Build lands on that phase,
    // after the refresh that navigating to the Spec step starts.
    [Fact]
    public async Task ShowPhase_FromBuild_SelectsThatPhase()
    {
        var folder = Path.Combine(_root, "specs", "todo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "requirements.md"), "# R\n### R1 — List\n- **R1.1** Show items.\n");
        File.WriteAllText(Path.Combine(folder, "tasks.md"), "# Tasks\n- [ ] T1 Show _(R1.1)_\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        var ws = h.Sut.Workspace!;
        ws.SelectedPhase = ws[SpecPhase.Tasks];

        // Design, not the suggested Requirements, so a refresh that resets the pick can't pass this.
        _navigator!.ShowPhase(SpecPhase.Design);
        h.Sut.OnNavigatedTo(null!);
        await WaitUntilAsync(() => h.Sut.Workspace?.SelectedPhase.Phase == SpecPhase.Design);

        Assert.Equal(SpecPhase.Design, h.Sut.Workspace!.SelectedPhase.Phase);
    }

    // specs/quick-run T5: the Quick prompt card replaces the picker and workspace while it's open,
    // and the footer drives the run.
    [Fact]
    public async Task QuickRun_OpenHidesThePickerAndDrivesTheFooter()
    {
        WriteSpec();
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        Assert.True(h.Sut.ShowPicker);

        h.Sut.QuickRun!.OpenCommand.Execute(null);

        Assert.True(h.Sut.ShowQuickRun);
        Assert.False(h.Sut.ShowPicker);
        Assert.False(h.Sut.ShowWorkspace);
        Assert.False(h.Sut.ShowDescribe);
        Assert.Equal("Plan, build, test and push →", h.Sut.FlowPrimaryLabel);
        Assert.Same(h.Sut.QuickRun.StartCommand, h.Sut.FlowPrimaryCommand);

        h.Sut.QuickRun.CloseCommand.Execute(null);

        Assert.False(h.Sut.ShowQuickRun);
        Assert.True(h.Sut.ShowPicker);
    }

    [Fact]
    public async Task QuickRun_NotRegistered_HasNoCard()
    {
        var h = await CreateAsync();

        Assert.False(h.Sut.HasQuickRun);
        Assert.False(h.Sut.ShowQuickRun);
    }

    [Fact]
    public async Task WithNoSpecs_AsksForADescription()
    {
        var h = await CreateAsync();

        await h.Sut.RefreshAsync();

        Assert.False(h.Sut.HasSpecs);
        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.ShowPicker);
        Assert.False(h.Sut.ShowChecklist);
        Assert.Equal("Draft requirements →", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.FlowPrimaryIsKeyboardSafe);
        Assert.Same(h.Sut.DraftRequirementsCommand, h.Sut.FlowPrimaryCommand);
        Assert.Equal("Describe the feature you want to build.", h.Sut.FlowInstruction);
        Assert.False(h.Sut.DraftSpecCommand.CanExecute(null));
        Assert.False(h.Sut.DraftRequirementsCommand.CanExecute(null));

        h.Sut.FeatureDescription = "A CSV to JSON converter";

        Assert.True(h.Sut.DraftSpecCommand.CanExecute(null));
        Assert.True(h.Sut.DraftRequirementsCommand.CanExecute(null));
    }

    // specs/ease-of-use T16 (R2.2, R2.3): the planning choice follows the description, and the
    // footer follows the choice.
    [Fact]
    public async Task Planning_SuggestsFromTheDescription_AndTheFooterFollows()
    {
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        Assert.Equal(PlanningLevel.FullSpec, h.Sut.SelectedPlanning);

        h.Sut.FeatureDescription = "Fix the typo in the --help text";
        await h.Sut.SuggestionUpdate;

        Assert.Equal(PlanningLevel.JustDoIt, h.Sut.SuggestedPlanning);
        Assert.Equal(PlanningLevel.JustDoIt, h.Sut.SelectedPlanning);
        Assert.True(h.Sut.PlanningOptions[2].IsSuggested && h.Sut.PlanningOptions[2].IsSelected);
        Assert.Equal("Start quick run →", h.Sut.FlowPrimaryLabel);
        Assert.Same(h.Sut.StartJustDoItCommand, h.Sut.FlowPrimaryCommand);

        h.Sut.FeatureDescription = "Add an option to pick which columns go into the JSON output";
        await h.Sut.SuggestionUpdate;

        Assert.Equal(PlanningLevel.TaskList, h.Sut.SelectedPlanning);
        Assert.Equal("Draft tasks →", h.Sut.FlowPrimaryLabel);
        Assert.Same(h.Sut.DraftSpecCommand, h.Sut.FlowPrimaryCommand);

        h.Sut.FeatureDescription = string.Join(' ', Enumerable.Repeat("word", 61));
        await h.Sut.SuggestionUpdate;

        Assert.Equal("Draft requirements →", h.Sut.FlowPrimaryLabel);
        Assert.Same(h.Sut.DraftRequirementsCommand, h.Sut.FlowPrimaryCommand);
    }

    // Design §2: a pick made in the card wins over later suggestions, and is remembered per project.
    [Fact]
    public async Task Planning_AnExplicitPickSticks_AndIsRemembered()
    {
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();

        h.Sut.PlanningOptions[1].SelectCommand.Execute(null);
        h.Sut.FeatureDescription = string.Join(' ', Enumerable.Repeat("word", 80));
        await h.Sut.SuggestionUpdate;

        Assert.Equal(PlanningLevel.TaskList, h.Sut.SelectedPlanning);
        Assert.Equal(PlanningLevel.FullSpec, h.Sut.SuggestedPlanning);
        await WaitUntilAsync(() => _settings.Contains(FlowSettingsKeys.LastPlanningByFolder));
        var saved = await _settings.ReadSettingAsync<Dictionary<string, string>>(FlowSettingsKeys.LastPlanningByFolder);
        Assert.Equal("TaskList", saved![_root]);
    }

    // R2.3: with nothing typed, the project's last pick; once there's text, the suggestion.
    [Fact]
    public async Task Planning_UsesTheLastPick_UntilThereIsText()
    {
        await _settings.SaveSettingAsync(FlowSettingsKeys.LastPlanningByFolder, new Dictionary<string, string> { [_root] = "TaskList" });
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        await WaitUntilAsync(() => h.Sut.SelectedPlanning == PlanningLevel.TaskList);

        h.Sut.FeatureDescription = string.Join(' ', Enumerable.Repeat("word", 80));
        await h.Sut.SuggestionUpdate;

        Assert.Equal(PlanningLevel.FullSpec, h.Sut.SelectedPlanning);
    }

    // R2.4: Just do it is off under enforced review, with the quick run's reason, and isn't suggested.
    [Fact]
    public async Task Planning_JustDoItIsOff_WhenReviewIsEnforced()
    {
        var review = new FakeReviewPolicyProvider();
        review.Set(Paarde.Core.Review.ReviewMode.Required);
        var h = await CreateAsync(withQuickRun: true, quickRunReview: review);
        await h.Sut.RefreshAsync();

        h.Sut.FeatureDescription = "Fix the typo in the --help text";
        await h.Sut.SuggestionUpdate;

        var justDoIt = h.Sut.PlanningOptions[2];
        Assert.False(justDoIt.IsEnabled);
        Assert.StartsWith("Code review is enforced", justDoIt.HelpText);
        Assert.False(justDoIt.SelectCommand.CanExecute(null));
        Assert.Equal(PlanningLevel.TaskList, h.Sut.SelectedPlanning);
        Assert.False(h.Sut.StartJustDoItCommand.CanExecute(null));
    }

    // Design §2: Just do it hands the description to the quick run, which shows the run.
    [Fact]
    public async Task Planning_JustDoIt_StartsTheQuickRun()
    {
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "Fix the typo in the --help text";
        await h.Sut.SuggestionUpdate;

        h.Sut.FlowPrimaryCommand!.Execute(null);

        Assert.True(h.Sut.ShowQuickRun);
        Assert.False(h.Sut.ShowDescribe);
        Assert.Equal("Fix the typo in the --help text", h.Sut.QuickRun!.RunPrompt);
        Assert.Equal(string.Empty, h.Sut.QuickRun.Prompt);
        await h.Sut.QuickRun.Completion;
        Assert.True(h.Sut.QuickRun.IsFinished);
    }

    // specs/quick-run T9 (R7.2, R7.4): a prompt too long for a quick run becomes a full spec whose
    // requirements the agent drafts, and the page says why.
    [Fact]
    public async Task QuickRun_LongPrompt_OpensAFullSpecDraftingRequirements()
    {
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        var description = "Add an import wizard " + string.Join(' ', Enumerable.Repeat("with steps", 35));
        var folder = Path.GetDirectoryName(SpecScaffold.NewSpecPath(_root, description))!;
        var relative = Path.GetRelativePath(_root, Path.Combine(folder, "requirements.md")).Replace('\\', '/');
        AgentWrites(relative, "# Import\n### R1 — Wizard\n- **R1.1** Show the steps.\n");
        var quick = h.Sut.QuickRun!;
        quick.OpenCommand.Execute(null);
        quick.Prompt = description;

        await quick.StartCommand.ExecuteAsync(null);
        await h.Sut.HandoffCompletion;

        Assert.Equal(QuickRunStage.HandedOff, quick.Stage);
        Assert.False(h.Sut.ShowQuickRun);
        Assert.True(File.Exists(Path.Combine(folder, "requirements.md")));
        Assert.Contains("Add an import wizard", _llm.LastPrompt);
        Assert.Equal(SpecPhase.Requirements, h.Sut.Workspace!.SelectedPhase.Phase);
        Assert.Equal("Approve requirements ✓", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.HasHandoffNote);
        Assert.Equal(string.Empty, h.Sut.FeatureDescription);
    }

    // specs/quick-run T9 (R7.3): a plan with more tasks than a quick run builds opens on the Spec
    // step for review, unapproved, and nothing is built.
    [Fact]
    public async Task QuickRun_BigPlan_OpensTheTasksPhaseForReview()
    {
        var h = await CreateAsync(withQuickRun: true);
        await h.Sut.RefreshAsync();
        const string Prompt = "Add an export command";
        var tasksPath = SpecScaffold.NewSpecPath(_root, Prompt);
        var plan = "# Export\n\n## Tasks\n\n" + string.Concat(Enumerable.Range(1, QuickRunViewModel.MaxQuickTasks + 1).Select(i => $"- [ ] Step {i}\n"));
        AgentWrites(Path.GetRelativePath(_root, tasksPath).Replace('\\', '/'), plan);
        var quick = h.Sut.QuickRun!;
        quick.OpenCommand.Execute(null);
        quick.Prompt = Prompt;

        await quick.StartCommand.ExecuteAsync(null);
        await h.Sut.HandoffCompletion;

        Assert.Equal(QuickRunStage.HandedOff, quick.Stage);
        Assert.False(h.Sut.ShowQuickRun);
        Assert.Null(SpecStatusFile.Read(Path.GetDirectoryName(tasksPath)!).GetApproval(SpecPhase.Tasks));
        Assert.Equal(SpecPhase.Tasks, h.Sut.Workspace!.SelectedPhase.Phase);
        Assert.StartsWith("Approve", h.Sut.FlowPrimaryLabel);
        Assert.Contains($"{QuickRunViewModel.MaxQuickTasks + 1} tasks", h.Sut.HandoffNote);

        quick.OpenCommand.Execute(null);
        Assert.False(h.Sut.HasHandoffNote);
    }

    // specs/ease-of-use T12 (R1.4): drafting is off while the agent can't be reached, and says why.
    [Fact]
    public async Task AgentGateBlocked_TurnsDraftingOff_AndSaysWhy()
    {
        var gate = new FakeAgentGate();
        var h = await CreateAsync(gate: gate);
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "A CSV to JSON converter";

        gate.Block();

        Assert.False(h.Sut.DraftSpecCommand.CanExecute(null));
        Assert.False(h.Sut.DraftRequirementsCommand.CanExecute(null));
        Assert.Equal("Fix the agent setup on the Project step.", h.Sut.FlowHelp);

        gate.Unblock();

        Assert.True(h.Sut.DraftRequirementsCommand.CanExecute(null));
    }

    // specs/enforced-code-review T19 (R4.2).
    [Fact]
    public async Task EnforcedReview_ApproveShowsAQuestion_AndThePrimaryPointsAtIt()
    {
        WriteSpec();
        var policy = new FakeReviewPolicyProvider();
        policy.Set(Paarde.Core.Review.ReviewMode.Required);
        var llm = new FakeLlmRunner { ResultToReturn = new() { Success = true, Output = Review.ReviewTestData.QuestionJson("specs/demo/tasks.md") } };
        var h = await CreateAsync(approvalChecks: new SpecApprovalChecks(policy, new ReviewQuestionService(llm)));
        await h.Sut.RefreshAsync();

        await ApproveSelectedAsync(h);

        var check = h.Sut.Workspace!.SelectedPhase.ApprovalCheck;
        Assert.NotNull(check);
        // The test data has 2 questions per file, so the quiz is short (specs/clean-flow-ui R4.7, R4.9).
        Assert.Equal("Answer 2 questions to approve", h.Sut.FlowPrimaryLabel);
        Assert.Same(check.FocusCommand, h.Sut.FlowPrimaryCommand);
        Assert.Equal("Answer 2 questions about the tasks to approve them.", h.Sut.FlowInstruction);

        for (var i = 0; i < 2; i++)
        {
            if (check.Quiz.NextCommand.CanExecute(null))
            {
                await check.Quiz.NextCommand.ExecuteAsync(null);
            }

            check.Quiz.Question.Choose(check.Quiz.Question.Current!.CorrectIndex);
            await check.Quiz.Question.SubmitCommand.ExecuteAsync(null);
        }

        // R4.4: a passed quiz brings back Approve; it doesn't approve by itself.
        Assert.StartsWith("Approve", h.Sut.FlowPrimaryLabel);
        Assert.Equal(PhaseStatus.Draft, h.Sut.Workspace.SelectedPhase.Status);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)h.Sut.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.Null(h.Sut.Workspace.SelectedPhase.ApprovalCheck);
        Assert.Equal(PhaseStatus.Approved, h.Sut.Workspace.SelectedPhase.Status);
    }

    private static async Task ApproveSelectedAsync(Harness h) =>
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)h.Sut.Workspace!.SelectedPhase.ApproveCommand).ExecuteAsync(null);

    [Fact]
    public async Task ATaskListOnItsOwn_IsAQuickSpecToApproveThenBuild()
    {
        var path = WriteSpec();
        var h = await CreateAsync();

        await h.Sut.RefreshAsync();

        Assert.True(h.Sut.ShowPicker);
        Assert.True(h.Sut.ShowWorkspace);
        Assert.True(h.Sut.ShowChecklist);
        Assert.Equal(Path.GetDirectoryName(path), h.Sut.SelectedSpec?.FullPath);
        Assert.Equal("demo", h.Sut.SelectedSpec?.DisplayPath);
        Assert.Equal("Quick · Tasks ● 2/4", h.Sut.SelectedSpec?.Summary);
        Assert.Equal(SpecKind.Quick, h.Sut.Workspace!.Kind);
        Assert.Equal(SpecPhase.Tasks, h.Sut.Workspace.SelectedPhase.Phase);
        Assert.Equal("2 of 4 done", h.Sut.ProgressText);
        Assert.Equal("Tasks 2/4", h.Coordinator.SpecProgress);
        Assert.Equal("Approve tasks ✓", h.Sut.FlowPrimaryLabel);
        Assert.False(h.Sut.FlowPrimaryIsKeyboardSafe); // specs/ease-of-use R8.1
        Assert.False(h.Sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal("Review the tasks for demo.", h.Sut.FlowInstruction);
        Assert.Contains(h.Sut.Checklist, r => r.Title == "Tasks" && r.IsHeading);
        Assert.Contains(h.Sut.Checklist, r => r.Title == "Pick columns" && r.Depth == 1 && r.IsTask && !r.IsDone);
        Assert.DoesNotContain(h.Sut.Checklist, r => r.IsHighlighted);
        Assert.Equal(path, h.Spec.OpenSpecPath);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)h.Sut.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "spec.json")));
        Assert.Equal("Build the next task →", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal("Ready to build demo.", h.Sut.FlowInstruction);
        Assert.Equal("Quick · Tasks ✓ 2/4", h.Sut.SelectedSpec?.Summary);

        await h.Sut.BuildCommand.ExecuteAsync(null);

        Assert.Equal(FlowStep.Implement, h.Coordinator.CurrentStep);
        Assert.StartsWith("Build ", h.Build.SummaryTitle);
        Assert.Contains("Pick columns", h.Prompt.PromptText);
    }

    [Fact]
    public async Task AFullSpec_WalksThroughEachGate()
    {
        var folder = Path.Combine(_root, "specs", "todo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "requirements.md"), "# R\n### R1 — List\n- **R1.1** Show items.\n- **R1.2** Add items.\n");
        File.WriteAllText(Path.Combine(folder, "tasks.md"), "# Tasks\n- [ ] T1 Show _(R1.1)_\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        var ws = h.Sut.Workspace!;

        Assert.Equal("Requirements ● · Design ○ · Tasks ● 0/1", h.Sut.SelectedSpec?.Summary);
        Assert.Equal(SpecPhase.Requirements, ws.SelectedPhase.Phase);
        Assert.Equal("Requirements · 1/3", h.Coordinator.SpecProgress);
        // specs/ease-of-use T8 (R4.1): the rail names the real blocker, not the gate's "design".
        Assert.Equal(SpecGate.ApproveRequirementsFirst, h.Coordinator.BuildWaitingReason);
        Assert.Equal("Approve requirements ✓", h.Sut.FlowPrimaryLabel);
        Assert.False(h.Sut.FlowPrimaryIsKeyboardSafe);
        Assert.Equal(FlowGuidance.PhasePurpose(SpecPhase.Requirements), h.Sut.FlowHelp);

        await ApproveSelectedAsync(h);

        Assert.Equal("Requirements approved.", h.Sut.FlowInstruction);
        Assert.Equal("Draft the design with agent →", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.FlowPrimaryIsKeyboardSafe);
        Assert.Equal("Next, the agent drafts the design from the approved requirements.", h.Sut.FlowHelp);

        ws.SelectedPhase = ws[SpecPhase.Tasks];

        Assert.Equal("Tasks 0/1", h.Coordinator.SpecProgress);
        Assert.Equal(SpecGate.ApproveDesignFirst, h.Coordinator.BuildWaitingReason);
        Assert.Equal("The tasks for todo have to wait.", h.Sut.FlowInstruction);
        // specs/ease-of-use R9.4: a locked phase offers the phase that unblocks it, not a dead Approve.
        Assert.Equal("Open the design →", h.Sut.FlowPrimaryLabel);
        Assert.True(h.Sut.FlowPrimaryIsNavigationOnly);
        Assert.Equal(SpecGate.ApproveDesignFirst, h.Sut.FlowHelp);
        h.Sut.FlowPrimaryCommand!.Execute(null);
        Assert.Same(ws[SpecPhase.Design], ws.SelectedPhase);

        // The agent writes nothing (FakeLlmRunner returns no files): Try again, or write it.
        ws.SelectedPhase = ws[SpecPhase.Requirements];
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)h.Sut.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.Equal(SpecPhase.Design, ws.SelectedPhase.Phase);
        Assert.Contains("Show items.", _llm.LastPrompt);
        Assert.Equal("Try again", h.Sut.FlowPrimaryLabel);
        Assert.Equal("The agent didn't write design.md. Try again, or write it yourself.", h.Sut.FlowHelp);

        ws.SelectedPhase.WriteFromTemplateCommand.Execute(null);

        Assert.True(ws.SelectedPhase.IsEditing);
        Assert.Contains("Design — todo", ws.SelectedPhase.EditText);
        Assert.Equal("Save the design", h.Sut.FlowPrimaryLabel);

        h.Sut.FlowPrimaryCommand!.Execute(null);

        Assert.False(ws.SelectedPhase.IsEditing);
        Assert.Equal("Approve design ✓", h.Sut.FlowPrimaryLabel);
        await ApproveSelectedAsync(h);
        h.Sut.NextPhaseCommand.Execute(null);

        Assert.Equal("Approve tasks ✓", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Tasks cover 1 of 2 requirements.", h.Sut.FlowHelp);

        _dialog.ConfirmResultQueue.Enqueue(false);
        await ApproveSelectedAsync(h);

        Assert.Equal("Approve tasks with gaps?", _dialog.LastConfirmTitle);
        Assert.Equal(PhaseStatus.Draft, ws.SelectedPhase.Status);

        await ApproveSelectedAsync(h);

        Assert.Equal("Build the next task →", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Requirements ✓ · Design ✓ · Tasks ✓ 0/1", h.Sut.SelectedSpec?.Summary);
    }

    [Fact]
    public async Task ATaskListFile_BuildsWithoutApproval()
    {
        File.WriteAllText(Path.Combine(_root, "ROADMAP.md"), "# Roadmap\n\n- [ ] Ship it\n");
        var h = await CreateAsync();

        await h.Sut.RefreshAsync();

        Assert.Equal(SpecKind.SingleDocument, h.Sut.Workspace!.Kind);
        Assert.Equal("ROADMAP.md", h.Sut.SelectedSpec?.Name);
        Assert.Equal("0/1 done", h.Sut.SelectedSpec?.Summary);
        Assert.Equal("Build the next task →", h.Sut.FlowPrimaryLabel);
        Assert.False(h.Sut.Workspace.SelectedPhase.CanApprove);
    }

    [Fact]
    public async Task AnApprovedTaskListWithNoTasks_SaysWhyItCannotBuild()
    {
        WriteSpec(text: "# Demo\n\n## Tasks\n\n- [ ] One\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        await ApproveSelectedAsync(h);
        File.WriteAllText(h.Sut.Workspace!.Spec.TasksPath, "# Demo\n\n## Tasks\n");

        h.Sut.Workspace.Reload();

        Assert.Equal("Build", h.Sut.FlowPrimaryLabel);
        Assert.Null(h.Sut.FlowPrimaryCommand);
        Assert.Equal("The task list has no tasks yet.", h.Sut.FlowHelp);
    }

    [Fact]
    public async Task ReopeningTheStep_ReturnsToTheLastSpecOpenInThisProject()
    {
        WriteSpec();
        var other = WriteSpec("other", "# Other\n\n- [ ] One\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        Assert.Equal("demo", h.Sut.SelectedSpec?.Name);

        h.Sut.SelectedSpec = h.Sut.Specs.Single(s => s.Name == "other");
        await Task.Delay(50);

        var again = await CreateAsync();
        await again.Sut.RefreshAsync();

        Assert.Equal("other", again.Sut.SelectedSpec?.Name);
        Assert.Equal(other, again.Spec.OpenSpecPath);
    }

    // Opening a project opens no spec: the step asks the user to choose one, and the task editor
    // has none open behind it, not even the one used last in that project.
    [Fact]
    public async Task OpeningAProject_OpensNoSpec_UntilTheUserChoosesOne()
    {
        WriteSpec();
        WriteSpec("other", "# Other\n\n- [ ] One\n");
        var first = await CreateAsync();
        await first.Sut.RefreshAsync();
        first.Sut.SelectedSpec = first.Sut.Specs.Single(s => s.Name == "other");
        await Task.Delay(50);

        var h = await CreateAsync(opensLastSpec: false);
        await h.Sut.RefreshAsync();

        Assert.Null(h.Sut.Workspace);
        Assert.Null(h.Sut.SelectedSpec);
        Assert.Null(h.Spec.OpenSpecPath);
        Assert.Equal("Choose what to build.", h.Sut.FlowInstruction);

        h.Sut.SelectedSpec = h.Sut.Specs.Single(s => s.Name == "demo");
        await WaitUntilAsync(() => h.Sut.Workspace is not null);

        Assert.Equal("demo", h.Sut.Workspace!.Spec.Name);
        Assert.NotNull(h.Spec.OpenSpecPath);
    }

    [Fact]
    public async Task FlowViews_OfTheOpenSpec()
    {
        WriteSpec();
        var h = await CreateAsync();
        Assert.Null(h.Spec.OpenSpecDisplayName);
        Assert.Empty(h.Spec.GetChecklist());
        Assert.Empty(h.Spec.GetOpenItemTitles());

        await h.Sut.RefreshAsync();

        Assert.Equal("demo", h.Spec.OpenSpecDisplayName);
        Assert.Equal(new[] { "Pick columns", "Add a --help flag" }, h.Spec.GetOpenItemTitles());
        Assert.Equal(new[] { "Parse the CSV", "Pretty print" }, h.Spec.GetDoneItemTitles());
        Assert.Equal(2, h.Spec.GetChecklist(highlightOpen: true).Count(r => r.IsHighlighted));
        Assert.True(await h.Spec.OpenSpecFileAsync(h.Spec.OpenSpecPath!));
    }

    [Fact]
    public async Task AnotherFileName_IsShownByName()
    {
        var path = Path.Combine(_root, "ROADMAP.md");
        File.WriteAllText(path, "# Roadmap\n\n- [ ] Ship it\n");
        var h = await CreateAsync();

        Assert.True(await h.Spec.OpenSpecFileAsync(path));

        Assert.Equal("ROADMAP", h.Spec.OpenSpecDisplayName);
    }

    [Fact]
    public async Task PickingAnotherSpec_OpensIt()
    {
        WriteSpec();
        var other = WriteSpec("other", "# Other\n\n- [ ] One\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.SelectedSpec = h.Sut.Specs.Single(s => s.Name == "other");
        await h.Spec.LastOperation;
        await Task.Delay(50);

        Assert.Equal(other, h.Spec.OpenSpecPath);
        Assert.Equal("0 of 1 done", h.Sut.ProgressText);
        Assert.Equal("Approve tasks ✓", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task ASpecWithNothingOpen_OffersTest()
    {
        WriteSpec(text: "# Demo\n\n- [x] Done already\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        await ApproveSelectedAsync(h);

        Assert.Equal("Test it →", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Every task in demo is done.", h.Sut.FlowInstruction);

        h.Sut.GoToTestCommand.Execute(null);

        Assert.Equal(FlowStep.Test, h.Coordinator.CurrentStep);
    }

    [Fact]
    public async Task NewSpecThenCancel_ReturnsToTheChecklist()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.NewSpecCommand.Execute(null);

        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.ShowPicker);
        Assert.Equal("Describe the new feature.", h.Sut.FlowInstruction);

        h.Sut.CancelNewSpecCommand.Execute(null);

        Assert.False(h.Sut.ShowDescribe);
        Assert.True(h.Sut.ShowChecklist);
        Assert.Equal("Approve tasks ✓", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task WriteItMyself_StartsAFullSpecWithRequirements()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "Add a login page";

        await h.Sut.WriteSpecMyselfCommand.ExecuteAsync(null);

        var path = Path.Combine(_root, "specs", "add-a-login-page", "requirements.md");
        Assert.True(File.Exists(path));
        Assert.Contains("Add a login page", File.ReadAllText(path));
        Assert.StartsWith("# Requirements — add-a-login-page", File.ReadAllText(path));
        Assert.False(h.Sut.ShowDescribe);
        Assert.Equal(string.Empty, h.Sut.FeatureDescription);
        var phase = h.Sut.Workspace!.SelectedPhase;
        Assert.Equal(SpecPhase.Requirements, phase.Phase);
        Assert.True(phase.IsEditing);
        Assert.Equal("Save the requirements", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Editing the requirements for add-a-login-page.", h.Sut.FlowInstruction);

        phase.CancelEditCommand.Execute(null);

        Assert.Equal("Approve requirements ✓", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task DraftSpec_WritesTheAgentsSpecAndPulsesBuild()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        _results.OnSetResult = () =>
        {
            if (_results.Tutorial.Length > 0 && _results.Files.Count == 0)
            {
                _results.Files.Add(new ProposedFileChangeViewModel("specs/csv-to-json/tasks.md", "# CSV to JSON\n\n## Tasks\n\n- [ ] Read the file\n"));
            }
        };
        h.Sut.FeatureDescription = "CSV to JSON";

        await h.Sut.DraftSpecCommand.ExecuteAsync(null);

        var path = Path.Combine(_root, "specs", "csv-to-json", "tasks.md");
        Assert.Equal(string.Empty, h.Sut.DraftError);
        Assert.True(File.Exists(path));
        Assert.Contains("CSV to JSON", _llm.LastPrompt);
        Assert.Equal(path, h.Spec.OpenSpecPath);
        Assert.False(h.Sut.IsDrafting);
        Assert.True(h.Sut.FlowPrimaryPulse);
        Assert.Equal("Approve tasks ✓", h.Sut.FlowPrimaryLabel);
        Assert.Equal("Here's the plan for csv-to-json. Does it look right?", h.Sut.FlowInstruction);
        Assert.Empty(_results.Files);
        Assert.Equal(string.Empty, h.Prompt.PromptText);
    }

    [Fact]
    public async Task DraftSpec_WithoutASpecFromTheAgent_ShowsAnError()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "CSV to JSON";

        await h.Sut.DraftSpecCommand.ExecuteAsync(null);

        Assert.Contains("didn't write tasks.md", h.Sut.DraftError);
        Assert.True(h.Sut.ShowDescribe);
        Assert.False(h.Sut.IsDrafting);
    }

    [Fact]
    public async Task Rework_HighlightsTheOpenItems()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        await ApproveSelectedAsync(h);

        h.Coordinator.ReworkSpec("tests failed");
        await h.Sut.RefreshAsync();

        Assert.True(h.Sut.IsReworking);
        Assert.Equal(2, h.Sut.Checklist.Count(r => r.IsHighlighted));
        Assert.Equal("Update the spec, then build again.", h.Sut.FlowInstruction);
    }

    [Fact]
    public async Task EditSpec_OpensTheFullEditorInsideTheSpecStep()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        h.Sut.EditSpecCommand.Execute(null);

        Assert.Equal(typeof(SpecTodoViewModel).FullName, _navigation.LastPageKey);
        Assert.Equal(FlowStep.Spec, h.Coordinator.CurrentStep);
    }

    private void AgentWrites(string relativePath, string content) =>
        _results.OnSetResult = () =>
        {
            if (_results.Tutorial.Length > 0 && _results.Files.Count == 0)
            {
                _results.Files.Add(new ProposedFileChangeViewModel(relativePath, content));
            }
        };

    // R3.7: the main way to start a spec: name, description, and the agent drafts the requirements.
    [Fact]
    public async Task DraftRequirements_CreatesTheSpecAndOpensItsRequirements()
    {
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        AgentWrites("specs/todo-app/requirements.md", "# Todo\n### R1 — List\n- **R1.1** Show items.\n");
        h.Sut.SpecName = "Todo app";
        h.Sut.FeatureDescription = "Keep a list of things to do";

        await h.Sut.DraftRequirementsCommand.ExecuteAsync(null);

        var path = Path.Combine(_root, "specs", "todo-app", "requirements.md");
        Assert.True(File.Exists(path));
        Assert.Contains("Keep a list of things to do", _llm.LastPrompt);
        Assert.Contains("specs/todo-app/requirements.md", _llm.LastPrompt);
        Assert.Equal(string.Empty, h.Sut.SpecName);
        Assert.Equal(string.Empty, h.Sut.FeatureDescription);
        Assert.Equal(SpecPhase.Requirements, h.Sut.Workspace!.SelectedPhase.Phase);
        Assert.Equal("Approve requirements ✓", h.Sut.FlowPrimaryLabel);
        Assert.Empty(_results.Files);
    }

    [Fact]
    public async Task WhileTheAgentDrafts_ThePrimaryStopsIt()
    {
        _llm.CompleteImmediately = false;
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        h.Sut.FeatureDescription = "Keep a list";

        var draft = h.Sut.DraftRequirementsCommand.ExecuteAsync(null);

        Assert.Equal("Stop", h.Sut.FlowPrimaryLabel);
        Assert.Same(h.Sut.CancelDraftCommand, h.Sut.FlowPrimaryCommand);
        Assert.Equal("The agent is writing the requirements…", h.Sut.FlowInstruction);

        h.Sut.FlowPrimaryCommand!.Execute(null);
        await draft;

        Assert.True(h.Sut.Workspace!.SelectedPhase.IsMissing);
        Assert.Equal("Draft the requirements with agent →", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task ARevision_IsAcceptedFromThePrimary()
    {
        var folder = Path.Combine(_root, "specs", "todo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "requirements.md"), "# R\n- **R1.1** Show.\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        var req = h.Sut.Workspace!.SelectedPhase;
        AgentWrites("specs/todo/requirements.md", "# R\n- **R1.1** Show.\n- **R1.2** Add.\n");
        req.ReviseInstruction = "Add adding";

        await req.ReviseCommand.ExecuteAsync(null);

        Assert.Equal("Accept the changes ✓", h.Sut.FlowPrimaryLabel);
        Assert.False(h.Sut.FlowPrimaryIsKeyboardSafe);
        Assert.Equal("Check the agent's changes to the requirements for todo.", h.Sut.FlowInstruction);

        h.Sut.FlowPrimaryCommand!.Execute(null);

        Assert.Contains("R1.2", File.ReadAllText(Path.Combine(folder, "requirements.md")));
        Assert.Equal("Approve requirements ✓", h.Sut.FlowPrimaryLabel);
    }

    [Fact]
    public async Task WithoutAProject_NothingCanBeDrafted()
    {
        var h = await CreateAsync(workingDirectory: false);
        h.Sut.OnNavigatedTo(null!);
        h.Sut.FeatureDescription = "Something";

        Assert.False(h.Sut.DraftSpecCommand.CanExecute(null));
        Assert.False(h.Sut.WriteSpecMyselfCommand.CanExecute(null));
        h.Sut.CancelDraftCommand.Execute(null);
        h.Sut.OnNavigatedFrom();
        Assert.False(h.Sut.DraftRequirementsCommand.CanExecute(null));
        Assert.Equal("Draft tasks →", h.Sut.FlowPrimaryLabel);
        h.Sut.Dispose();
    }

    [Fact]
    public async Task EditorFlowPage_DoneEditingOrSaveAndGoBack()
    {
        WriteSpec();
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();
        var factory = new FlowPageAdapterFactory(new EmptyServiceProvider());
        factory.Initialize(h.Coordinator);

        var page = factory.Create(h.Spec, h.Coordinator)!;

        Assert.Same(page, factory.Create(h.Spec, h.Coordinator));
        Assert.Null(factory.Create(new object(), h.Coordinator));
        Assert.Equal(FlowStep.Spec, page.FlowStep);
        Assert.Equal("Done editing →", page.FlowPrimaryLabel);
        Assert.Equal("← Back to the checklist", page.FlowBackLabel);

        h.Spec.Checklist.ToggleCheckedCommand.Execute(h.Spec.Checklist.RootItems.SelectMany(r => r.SelfAndDescendants()).First(r => r.Title == "Add a --help flag"));

        Assert.Equal("Save and go back", page.FlowPrimaryLabel);

        h.Coordinator.GoTo(FlowStep.Spec);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)page.FlowPrimaryCommand!).ExecuteAsync(null);

        Assert.False(h.Spec.HasPendingChanges);
        Assert.Contains("- [x] Add a --help flag", File.ReadAllText(h.Spec.OpenSpecPath!));
        Assert.Equal("Done editing →", page.FlowPrimaryLabel);

        page.FlowBackCommand!.Execute(null);

        Assert.Equal(FlowStep.Spec, h.Coordinator.CurrentStep);
        Assert.Equal(FlowEntryReason.Back, h.Coordinator.LastEntryReason);
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    // specs/sdd-workflow T20/T21: the open spec's build context, and ticking the agent's claims in tasks.md.
    [Fact]
    public async Task TheOpenSpec_ResolvesAndTicksClaimedTasks()
    {
        var path = WriteSpec(text: "# Demo\n\n## Tasks\n\n- [x] **T1** Parse the CSV\n- [ ] **T2** Write the JSON _(R1.1)_\n- [ ] Add a --help flag\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        var context = h.Spec.GetBuildContext()!;
        Assert.Equal(["T2", "#3"], context.OpenTasks.Select(t => t.Id));
        Assert.Equal(["R1.1"], context.OpenTasks[0].Covers);

        var resolved = h.Spec.ResolveTasks(["**t2**", "3", "T1", "T2", "T9"]);
        Assert.Equal(["T2", "#3"], resolved.Select(t => t.Id));
        Assert.Empty(h.Spec.ResolveTasks([]));

        Assert.Equal(1, await h.Spec.MarkTasksDoneAsync(["T2"]));
        Assert.Contains("- [x] **T2** Write the JSON _(R1.1)_", File.ReadAllText(path));
        Assert.Contains("- [ ] Add a --help flag", File.ReadAllText(path));
        Assert.Equal(0, await h.Spec.MarkTasksDoneAsync(["T2"]));
    }

    // specs/spec-closed-loop T10 (R3.7): reopening unticks and notes the task in one save.
    [Fact]
    public async Task TheOpenSpec_ReopensTasksWithANote()
    {
        var path = WriteSpec(text: "# Demo\n\n## Tasks\n\n- [x] **T1** Parse the CSV _(R1.1)_\n- [ ] **T2** Write the JSON\n- [x] **T3** Help\n");
        var h = await CreateAsync();
        await h.Sut.RefreshAsync();

        var reopened = await h.Spec.ReopenTasksAsync(new Dictionary<string, string>
        {
            ["T1"] = "_2026-12-18: Reopened — R1.1 changed._",
            ["T2"] = "_not done, so no note_",
        });

        Assert.Equal(1, reopened);
        var text = File.ReadAllText(path);
        Assert.Contains("- [ ] **T1** Parse the CSV _(R1.1)_\n  _2026-12-18: Reopened — R1.1 changed._\n- [ ] **T2**", text);
        Assert.DoesNotContain("no note", text);
        Assert.Contains("- [x] **T3** Help", text);
    }

    [Fact]
    public async Task WithNoSpecOpen_ThereIsNoBuildContext()
    {
        var h = await CreateAsync();

        Assert.Null(h.Spec.GetBuildContext());
        Assert.Empty(h.Spec.ResolveTasks(["T1"]));
        Assert.Equal(0, await h.Spec.MarkTasksDoneAsync(["T1"]));
    }
}
