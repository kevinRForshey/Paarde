using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Readiness;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Review;

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.ViewModels;

public enum BuildPhase
{
    // The request summary and Run agent.
    Ready,

    // The agent's live output and Stop.
    Running,

    // The proposed changes and Apply changes.
    Review,

    // The run finished without proposing file changes.
    NoChanges,

    // The changes are on disk; Continue to Test.
    Applied,
}

// The guided flow's Build step: what used to be Compose and Review on one page. Ready shows a
// plain summary of what the agent will build (from the spec, or the failed checks after Test);
// Running shows its live output; Review shows the proposed changes with Apply; Applied pulses
// "Test it →". Nothing moves on by itself.
public sealed partial class BuildStepViewModel : ObservableObject, IFlowStepPage, INavigationAware
{
    private readonly IFlowCoordinator _coordinator;
    private readonly PromptViewModel _prompt;
    private readonly TutorialViewModel _tutorial;
    private readonly IFlowSpecSource _spec;
    private readonly IPromptResultStore _results;
    private readonly IFlowUndoService? _undo;
    private bool _hasResult;
    private bool _applied;
    private bool _runningHere;

    // The spec task this round builds (one task per run). Ticked in tasks.md when its changes are
    // applied. Null for a typed request or a Fix round.
    private BuildTask? _currentTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady), nameof(IsRunning), nameof(IsReview), nameof(IsNoChanges), nameof(IsApplied), nameof(ShowOutput), nameof(ShowChanges), nameof(CanUndoChanges))]
    private BuildPhase phase;

    // "Edit request": the raw prompt box under the summary.
    [ObservableProperty]
    private bool isEditingRequest;

    // The spec tasks this request builds, with IDs and covered requirements (T20). Empty for a
    // typed request or a Fix round, which show the plain summary items instead.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTasks))]
    private IReadOnlyList<BuildTask> tasks = [];

    // Why the open spec can't be built yet ("Approve the design first."), shown instead of Run.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBlocked), nameof(SummaryTitle))]
    private string? blockedReason;

    // "3 more tasks after this one." on the Ready card.
    [ObservableProperty]
    private string? laterTasksText;

    // After Apply: "Marked T3 done in tasks.md." (or why it couldn't be).
    [ObservableProperty]
    private string? taskDoneText;

    // After Apply: the task the next run would build, offered beside "Test, review and commit".
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextTask), nameof(NextTaskLabel))]
    private BuildTask? nextTask;

    // specs/ease-of-use R3.3: what Undo did, shown as the Ready state's help line afterwards.
    [ObservableProperty]
    private string? undoText;

    [ObservableProperty]
    private string flowPrimaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? flowPrimaryCommand;

    [ObservableProperty]
    private bool flowPrimaryIsNavigationOnly;

    // specs/ease-of-use R8.1: Ctrl+Enter may run it (navigate, draft, run the agent, run checks).
    [ObservableProperty]
    private bool flowPrimaryIsKeyboardSafe;

    [ObservableProperty]
    private string? flowStatus;

    [ObservableProperty]
    private string? flowInstruction;

    [ObservableProperty]
    private string? flowHelp;

    [ObservableProperty]
    private bool flowPrimaryPulse;

    // specs/code-mode T21 (R9.1): the task list's Edit code by hand button binds here.
    public ManualTaskBarViewModel? ManualTask { get; }

    public BuildStepViewModel(
        IFlowCoordinator coordinator,
        PromptViewModel prompt,
        TutorialViewModel tutorial,
        IFlowSpecSource spec,
        IPromptResultStore results,
        CodeReviewViewModel? codeReview = null,
        IFlowUndoService? undo = null,
        ISpecStepNavigator? specNavigator = null,
        IAgentGate? agentGate = null,
        ManualTaskBarViewModel? manualTask = null)
    {
        ManualTask = manualTask;
        _undo = undo;
        _agentGate = agentGate;
        if (agentGate is not null)
        {
            // specs/ease-of-use R1.4: Run agent is off while the agent can't be reached.
            agentGate.Changed += (_, _) =>
            {
                RunAgentCommand.NotifyCanExecuteChanged();
                Update();
            };
        }

        _specNavigator = specNavigator;
        if (undo is not null)
        {
            undo.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(CanUndoChanges));
                UndoChangesCommand.NotifyCanExecuteChanged();
            };
        }

        CodeReview = codeReview;
        _coordinator = coordinator;
        _prompt = prompt;
        _tutorial = tutorial;
        _spec = spec;
        _results = results;

        tutorial.DeferPostApplyChecksToFlow = true;
        tutorial.Applied += OnApplied;
        tutorial.Files.CollectionChanged += (_, _) => Update();
        prompt.PropertyChanged += OnPromptPropertyChanged;
        coordinator.PropertyChanged += OnCoordinatorPropertyChanged;
        if (codeReview is not null)
        {
            codeReview.GateChanged += (_, _) => Update();
        }

        Update();
    }

    // specs/enforced-code-review T15: the review rows, shown in place of the plain change list when
    // review is enforced. Null in tests that don't need it.
    public CodeReviewViewModel? CodeReview { get; }

    public bool ShowCodeReview => IsReview && CodeReview is { IsEnforced: true };

    public FlowStep FlowStep => FlowStep.Implement;

    public PromptViewModel Prompt => _prompt;

    public TutorialViewModel Review => _tutorial;

    public bool IsReady => Phase == BuildPhase.Ready;

    public bool IsRunning => Phase == BuildPhase.Running;

    public bool IsReview => Phase == BuildPhase.Review;

    public bool IsNoChanges => Phase == BuildPhase.NoChanges;

    public bool IsApplied => Phase == BuildPhase.Applied;

    // R3.1: Undo on the Applied card, while the batch hasn't been committed.
    public bool CanUndoChanges => IsApplied && _undo?.HasBatch == true;

    // The agent's explanation: live while it runs, and kept for reading afterwards.
    public bool ShowOutput => Phase is BuildPhase.Running or BuildPhase.NoChanges;

    public bool ShowChanges => Phase is BuildPhase.Review or BuildPhase.Applied;

    public bool HasTasks => Tasks.Count > 0;

    public bool HasNextTask => NextTask is not null;

    public string NextTaskLabel => NextTask is { } task ? $"Build the next task: {FlowPrompts.SummaryLine(task)}" : string.Empty;

    // The tick written after Apply, for tests to await.
    internal Task PendingTaskTick { get; private set; } = Task.CompletedTask;

    public bool IsBlocked => BlockedReason is not null;

    public bool HasSummary => !string.IsNullOrWhiteSpace(_prompt.RequestSummaryTitle);

    public string SummaryTitle => _prompt.RequestSummaryTitle ?? (IsBlocked ? "Nothing to build yet" : "Your request");

    public void OnNavigatedTo(object parameter)
    {
        var reason = _coordinator.EntryReasonFor(typeof(BuildStepViewModel).FullName!);
        if (string.IsNullOrWhiteSpace(_prompt.PromptText) && !_prompt.IsRunning && !_hasResult)
        {
            PrepareFromSpec();
        }

        // Test's "Fix it" loads the failures as the request and starts a new round here. Start the
        // agent on them straight away: stopping at Ready ("Ready to build", Run agent) looked like
        // the task was starting over instead of the failure being fixed. Once per round, so coming
        // back to this step after stopping the run doesn't start it again.
        if (reason == FlowEntryReason.Fix && _fixRun != _coordinator.RunNumber
            && !string.IsNullOrWhiteSpace(_prompt.PromptText) && !_hasResult && RunAgentCommand.CanExecute(null))
        {
            _fixRun = _coordinator.RunNumber;
            RunAgentCommand.Execute(null);
            return;
        }

        Update();
    }

    // The round started by Test's "Fix it" (0: none), for the wording while it runs.
    private int _fixRun;

    private bool IsFixRound => _fixRun != 0 && _fixRun == _coordinator.RunNumber;

    public void OnNavigatedFrom()
    {
    }

    // Loads "build the open spec tasks" as the request (Spec step's Build button, or arriving here
    // with nothing to run). T20: the tasks carry their IDs and covered requirements, the prompt
    // includes the requirements and design, and a spec whose gate says no isn't built (R2.7).
    public void PrepareFromSpec()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        var context = _spec.GetBuildContext();
        CodeReview?.SetActiveSpec(context?.Spec);
        _coordinator.SetBuildWaitingReason(FlowGuidance.BuildWaitingReason(context?.Gate));
        var tasks = _spec.GetOpenTasks();
        string prompt;
        string? title;
        // specs/ease-of-use R4.2: name the phase the primary opens, the same reason the rail shows.
        BlockedReason = context is { CanBuild: false } && tasks.Count > 0
            ? FlowGuidance.BuildWaitingReason(context.Gate) ?? context.Gate.BuildBlockedReason
            : null;
        _blockingPhase = BlockedReason is null ? null : context?.Gate.BlockingPhase;
        if (_spec.OpenSpecPath is null || tasks.Count == 0 || BlockedReason is not null)
        {
            prompt = string.Empty;
            title = null;
            tasks = [];
        }
        else
        {
            // One task per run: the agent builds the first open task, then the user chooses
            // between the next task and Test (so a run never redoes the whole spec).
            prompt = FlowPrompts.Implement(_spec.OpenSpecPath, folder, tasks, context?.RequirementsText, context?.DesignText);
            title = FlowPrompts.TaskTitle(tasks[0]);
        }

        var later = Math.Max(0, tasks.Count - 1);
        _currentTask = tasks.Count > 0 ? tasks[0] : null;
        var target = _currentTask is { Id.Length: > 0 } && context?.Spec.FolderPath is { } specFolder
            ? new BuildTarget(specFolder, [_currentTask.Id])
            : null;
        _prompt.LoadLaunchRequest(new PromptLaunchRequest(prompt, folder, AutoRun: false, title,
            _currentTask is null ? [] : [FlowPrompts.SummaryLine(_currentTask)], Target: target));
        ResetRound();
        Tasks = _currentTask is null ? [] : [_currentTask];
        LaterTasksText = later == 0 ? null : $"{later} more task{(later == 1 ? "" : "s")} after this one. You'll choose whether to build the next one or test first.";
        IsEditingRequest = string.IsNullOrWhiteSpace(prompt) && BlockedReason is null;
        Update();
    }

    private void ResetRound()
    {
        _hasResult = false;
        _applied = false;
        TaskDoneText = null;
        NextTask = null;
        Update();
    }

    [RelayCommand]
    private void EditRequest() => IsEditingRequest = !IsEditingRequest;

    private bool CanRun() => !_prompt.IsRunning && !string.IsNullOrWhiteSpace(_prompt.PromptText) && _agentGate?.IsBlocked != true;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAgentAsync()
    {
        _hasResult = false;
        _applied = false;
        _runningHere = true;
        UndoText = null;
        IsEditingRequest = false;
        Update();
        try
        {
            await _prompt.RunPromptCommand.ExecuteAsync(null);
        }
        finally
        {
            _runningHere = false;
            // A cancelled or failed run with nothing to show goes back to Ready.
            _hasResult = _results.Files.Count > 0 || !string.IsNullOrWhiteSpace(_results.Tutorial);
            Update();
        }
    }

    [RelayCommand]
    private void Stop()
    {
        if (_prompt.CancelPromptCommand.CanExecute(null))
        {
            _prompt.CancelPromptCommand.Execute(null);
        }
    }

    // Back to Ready with the same request, to ask again.
    [RelayCommand]
    private void RunAgain()
    {
        _hasResult = false;
        _applied = false;
        Update();
    }

    [RelayCommand]
    private void OpenProjectStep() => _coordinator.GoTo(FlowStep.Folder, FlowEntryReason.Back);

    [RelayCommand]
    private void BackToSpec() => _coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back);

    private readonly ISpecStepNavigator? _specNavigator;
    private readonly IAgentGate? _agentGate;
    private SpecPhase? _blockingPhase;

    // specs/ease-of-use R4.2, R4.3: straight to what's missing (the phase to approve, or the spec
    // picker), not just back to Spec.
    [RelayCommand]
    private void OpenBlocker()
    {
        if (_specNavigator is not null)
        {
            _specNavigator.ShowPhase(_blockingPhase);
        }
        else
        {
            BackToSpec();
        }
    }

    [RelayCommand]
    private void GoToTest() => _coordinator.GoTo(FlowStep.Test, FlowEntryReason.AfterApply);

    // After Apply: a new round for the next open task, without testing first.
    [RelayCommand]
    private void BuildNextTask()
    {
        var goal = NextTask is { } task ? $"building {FlowPrompts.SummaryLine(task)}" : null;
        _prompt.LoadLaunchRequest(FlowPrompts.NextTaskRequest(_coordinator.WorkingDirectoryPath));
        _coordinator.StartNextRun(FlowEntryReason.Next, goal);
        PrepareFromSpec();
    }

    private void OnApplied(object? sender, EventArgs e)
    {
        _applied = true;
        UndoText = null;
        _undo?.Record(_tutorial.LastAppliedFiles, _spec.OpenSpecPath);
        _coordinator.CompleteStep(FlowStep.Implement);
        PendingTaskTick = TickCurrentTaskAsync();
        Update();
    }

    // The applied run built one task, so it's ticked in tasks.md; the next open task is offered.
    private async Task TickCurrentTaskAsync()
    {
        var task = _currentTask;
        _currentTask = null;
        if (task is { Id.Length: > 0 })
        {
            try
            {
                var ticked = await _spec.MarkTasksDoneAsync([task.Id]);
                if (ticked > 0)
                {
                    _undo?.AddTickedTasks([task.Id]);
                }

                TaskDoneText = ticked > 0
                    ? $"Marked {task.Id} done in the task list. Untick it on the Spec step if it isn't finished."
                    : $"Couldn't tick {task.Id} in the task list. Tick it on the Spec step instead.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TaskDoneText = $"Couldn't save the task list: {ex.Message}";
            }
        }

        NextTask = _spec.OpenSpecPath is null ? null : _spec.GetOpenTasks().FirstOrDefault();
        Update();
    }

    private bool CanUndo() => CanUndoChanges;

    // R3.3: restores the files, unticks the task and goes back to Ready with the same task.
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoChangesAsync()
    {
        if (_undo is null || await _undo.UndoAsync() is not { } outcome)
        {
            return;
        }

        PrepareFromSpec();
        UndoText = outcome.Message;
        Update();
    }

    private void OnPromptPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PromptViewModel.IsRunning):
            case nameof(PromptViewModel.PromptText):
            case nameof(PromptViewModel.IsSignInProblem):
                RunAgentCommand.NotifyCanExecuteChanged();
                Update();
                break;
            case nameof(PromptViewModel.StreamProgressDisplay):
                if (Phase == BuildPhase.Running)
                {
                    Update();
                }

                break;
            case nameof(PromptViewModel.RequestSummaryTitle):
                OnPropertyChanged(nameof(HasSummary));
                OnPropertyChanged(nameof(SummaryTitle));
                break;
        }
    }

    // A new round (Fix after a failed test, or Rework) starts from Ready with the new request.
    private void OnCoordinatorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IFlowCoordinator.RunNumber))
        {
            _currentTask = null;
            Tasks = [];
            LaterTasksText = null;
            BlockedReason = null;
            ResetRound();
        }
        else if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath))
        {
            _prompt.SetRequestSummary(null, null);
            Tasks = [];
            BlockedReason = null;
            ResetRound();
        }
    }

    private void Update()
    {
        Phase = (_runningHere || _prompt.IsRunning) && !_applied ? BuildPhase.Running
            : _applied ? BuildPhase.Applied
            : !_hasResult ? BuildPhase.Ready
            : _tutorial.Files.Count > 0 ? BuildPhase.Review
            : BuildPhase.NoChanges;

        FlowPrimaryPulse = false;
        OnPropertyChanged(nameof(ShowCodeReview));
        switch (Phase)
        {
            case BuildPhase.Running:
                Set("Agent is working…", null, false);
                FlowInstruction = IsFixRound ? "The agent is fixing the failed checks." : "The agent is building it.";
                FlowHelp = string.IsNullOrEmpty(_prompt.StreamProgressDisplay)
                    ? "You can watch what it's doing below. This can take a few minutes."
                    : _prompt.StreamProgressDisplay;
                break;

            case BuildPhase.Review:
                var count = _tutorial.Files.Count;
                Set($"Apply {count} change{(count == 1 ? "" : "s")}", _tutorial.ApplySelectedCommand, false);
                if (CodeReview is { IsEnforced: true } review)
                {
                    // R2.6: Apply stays disabled until the review is done, and says why.
                    FlowInstruction = "Review each change, then apply them.";
                    FlowHelp = review.BlockingReason ?? "Everything's reviewed. Apply when you're ready.";
                }
                else
                {
                    FlowInstruction = "Look over the changes, then apply them.";
                    FlowHelp = "Pick a file to see what changed. Untick anything you don't want.";
                }

                break;

            case BuildPhase.NoChanges:
                Set("Run again", RunAgainCommand, false, keyboardSafe: true);
                FlowInstruction = "The agent answered, but didn't change any files.";
                FlowHelp = "Read its answer below. Change the request and run it again, or move on to Test.";
                break;

            case BuildPhase.Applied:
                Set("Test it →", GoToTestCommand, true);
                FlowPrimaryPulse = true;
                FlowInstruction = HasNextTask
                    ? "The changes are in. Build the next task, or test, review and commit first."
                    : "The changes are in. Now let's check they work.";
                FlowHelp = HasNextTask
                    ? "Test it → builds the project, runs its tests, and then lets you save a commit."
                    : "Next we'll build the project and run its tests.";
                break;

            default:
                var empty = string.IsNullOrWhiteSpace(_prompt.PromptText);
                if (empty && BlockedReason is not null)
                {
                    Set(_blockingPhase is { } phase ? $"Open the {SpecPhaseViewModel.PhaseTitle(phase).ToLowerInvariant()} →" : "← Back to Spec", OpenBlockerCommand, true);
                    FlowInstruction = "This spec isn't ready to build yet.";
                    FlowHelp = BlockedReason;
                    break;
                }

                // specs/ease-of-use R1.5: the run failed to sign in, so running again won't help.
                if (_prompt.IsSignInProblem)
                {
                    Set("Fix sign-in on the Project step →", OpenProjectStepCommand, true);
                    FlowInstruction = "The agent isn't signed in.";
                    FlowHelp = $"Run \"{SignedInProbe.LoginCommand}\" in a terminal, then Check again on the Project step.";
                    break;
                }

                if (empty && _spec.OpenSpecPath is null && UndoText is null)
                {
                    Set("Choose or start a spec →", OpenBlockerCommand, true);
                    FlowInstruction = "No spec is open.";
                    FlowHelp = "Pick a spec on the Spec step, or describe what you want there. You can also type a request below.";
                    break;
                }

                Set("Run agent", RunAgentCommand, false, keyboardSafe: true);
                FlowInstruction = empty ? "Tell the agent what to build." : IsFixRound ? "Ready to fix the failed checks." : "Ready to build.";
                FlowHelp = _agentGate?.Reason ?? UndoText ?? (empty
                    ? "Type the request below, or go back to Spec and pick the items to build."
                    : "This is what the agent will do. Click Edit request to change it, then Run agent.");
                break;
        }
    }

    private void Set(string label, ICommand? command, bool navigationOnly, bool keyboardSafe = false)
    {
        FlowPrimaryLabel = label;
        FlowPrimaryCommand = command;
        FlowPrimaryIsNavigationOnly = navigationOnly;
        FlowPrimaryIsKeyboardSafe = navigationOnly || keyboardSafe;
    }

    partial void OnFlowHelpChanged(string? value) => FlowStatus = value;
}
