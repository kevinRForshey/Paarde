using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Services;

// Epic 35 R2 (specs/guided-flow design.md "Coordinator"). The steps are shown to the user as
// Project → Spec → Build → Test → Save; each has one page (Home, Spec, Build, Test, Save/Git).
// Moving between steps only ever happens when the user clicks: there is no auto-advance.
public sealed partial class FlowCoordinator : ObservableObject, IFlowCoordinator
{
    private static readonly Dictionary<FlowStep, string> StepPageKeys = new()
    {
        [FlowStep.Folder] = typeof(MainViewModel).FullName!,
        [FlowStep.Spec] = typeof(SpecStepViewModel).FullName!,
        [FlowStep.Implement] = typeof(BuildStepViewModel).FullName!,
        [FlowStep.Test] = typeof(TestViewModel).FullName!,
        [FlowStep.Git] = typeof(GitViewModel).FullName!,
    };

    private readonly INavigationService _navigationService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IFlowPageAdapterFactory _adapterFactory;
    private readonly HashSet<FlowStep> _done = [];
    private (string PageKey, FlowEntryReason Reason)? _pendingEntry;
    private readonly Task _savedWorkingDirectoryLoad = Task.CompletedTask;
    private readonly IWorkModeService? _workMode;
    private Task _workModeLoad = Task.CompletedTask;

    [ObservableProperty]
    private FlowStep currentStep = FlowStep.Folder;

    [ObservableProperty]
    private int runNumber = 1;

    [ObservableProperty]
    private string workingDirectoryPath = string.Empty;

    [ObservableProperty]
    private FlowEntryReason lastEntryReason = FlowEntryReason.User;

    [ObservableProperty]
    private IFlowStepPage? activePage;

    // Why the flow looped back for this round ("fix 2 failed checks"); null in round 1.
    [ObservableProperty]
    private string? roundGoal;

    public event EventHandler? StateChanged;

    private readonly ILogger<FlowCoordinator> _logger;

    public FlowCoordinator(
        INavigationService navigationService,
        IWorkingDirectoryContext workingDirectoryContext,
        ILocalSettingsService localSettingsService,
        IUiDispatcher uiDispatcher,
        IFlowPageAdapterFactory adapterFactory,
        ILogger<FlowCoordinator>? logger = null,
        IWorkModeService? workMode = null)
    {
        // specs/code-mode T3: assigned before the first OnWorkingDirectoryChanged below.
        _workMode = workMode;
        _logger = logger ?? NullLogger<FlowCoordinator>.Instance;
        _navigationService = navigationService;
        _localSettingsService = localSettingsService;
        _adapterFactory = adapterFactory;

        workingDirectoryContext.Changed += OnWorkingDirectoryChanged;
        if (!string.IsNullOrWhiteSpace(workingDirectoryContext.CurrentPath))
        {
            OnWorkingDirectoryChanged(workingDirectoryContext.CurrentPath);
        }
        else
        {
            _savedWorkingDirectoryLoad = LoadSavedWorkingDirectoryAsync();
        }

        _adapterFactory.Initialize(this);
    }

    public static string PageKeyFor(FlowStep step) => StepPageKeys[step];

    // specs/sdd-workflow R8.1: Paarde opens on the Spec step when the last project folder is still
    // on disk (SpecStepViewModel reopens the last spec chosen there), otherwise on the Project step.
    public static FlowStep StartupStep(string? folder, Func<string, bool> folderExists) =>
        !string.IsNullOrWhiteSpace(folder) && folderExists(folder) ? FlowStep.Spec : FlowStep.Folder;

    public async Task ResumeAsync()
    {
        await _savedWorkingDirectoryLoad;
        GoTo(StartupStep(WorkingDirectoryPath, Directory.Exists));
    }

    // specs/usability-improvement R6.1: the step's one name lives in FlowNames.
    public static string DisplayName(FlowStep step) => FlowNames.Step(step);

    public StepState GetStepState(FlowStep step)
    {
        if (ActivePage != null && step == CurrentStep)
        {
            return StepState.Current;
        }

        if (_done.Contains(step))
        {
            return StepState.Done;
        }

        if (GetBlockedReason(step) != null)
        {
            return StepState.Blocked;
        }

        return step == FlowStep.Implement && BuildWaitingReason != null ? StepState.Waiting : StepState.Upcoming;
    }

    public string? GetBlockedReason(FlowStep step) =>
        step is FlowStep.Folder or FlowStep.Done || !string.IsNullOrWhiteSpace(WorkingDirectoryPath)
            ? null
            : "Open a project first.";

    public bool IsStepDone(FlowStep step) => _done.Contains(step);

    public bool GoTo(FlowStep step, FlowEntryReason reason = FlowEntryReason.User)
    {
        if (step == FlowStep.Done)
        {
            step = FlowStep.Git;
        }

        return GoToPage(StepPageKeys[step], step, reason);
    }

    public bool GoToPage(string pageKey, FlowStep step, FlowEntryReason reason = FlowEntryReason.Next)
    {
        if (GetBlockedReason(step) != null)
        {
            return false;
        }

        // Moving forward with Next marks the step being left as done (R2.2).
        if (reason == FlowEntryReason.Next && step > CurrentStep && CurrentStep != FlowStep.Done)
        {
            MarkDone(CurrentStep);
        }

        LastEntryReason = reason;
        CurrentStep = step;

        _pendingEntry = (pageKey, reason);
        _navigationService.NavigateTo(pageKey);
        RaiseStateChanged();
        return true;
    }

    // Why the page is being shown: the reason the flow navigated to it, or User when it was
    // reached some other way (nav pane, palette, frame Back). Read in OnNavigatedTo, which runs
    // before SetActivePage clears it.
    public FlowEntryReason EntryReasonFor(string pageKey) =>
        _pendingEntry is { } entry && entry.PageKey == pageKey ? entry.Reason : FlowEntryReason.User;

    public bool GoNext() => CurrentStep < FlowStep.Git && GoTo(CurrentStep + 1, FlowEntryReason.Next);

    public bool GoBack() => CurrentStep > FlowStep.Folder && GoTo(CurrentStep == FlowStep.Done ? FlowStep.Git : CurrentStep - 1, FlowEntryReason.Back);

    public void CompleteStep(FlowStep step)
    {
        if (MarkDone(step))
        {
            RaiseStateChanged();
        }
    }

    public void StartNextRun(FlowEntryReason reason, string? goal = null)
    {
        RunNumber++;
        RoundGoal = string.IsNullOrWhiteSpace(goal) ? "build the next task" : goal;
        _done.Remove(FlowStep.Implement);
        _done.Remove(FlowStep.Test);
        _done.Remove(FlowStep.Git);
        _done.Remove(FlowStep.Done);
        GoTo(FlowStep.Implement, reason);
    }

    public void ReworkSpec(string? goal = null)
    {
        RunNumber++;
        RoundGoal = string.IsNullOrWhiteSpace(goal) ? "update the spec" : goal;
        _done.Remove(FlowStep.Spec);
        _done.Remove(FlowStep.Implement);
        _done.Remove(FlowStep.Test);
        _done.Remove(FlowStep.Git);
        _done.Remove(FlowStep.Done);
        GoTo(FlowStep.Spec, FlowEntryReason.Rework);
    }

    public string? SpecProgress { get; private set; }

    public void SetSpecProgress(string? text)
    {
        if (SpecProgress != text)
        {
            SpecProgress = text;
            OnPropertyChanged(nameof(SpecProgress));
        }
    }

    public string? BuildWaitingReason { get; private set; }

    public void SetBuildWaitingReason(string? reason)
    {
        if (BuildWaitingReason != reason)
        {
            BuildWaitingReason = reason;
            OnPropertyChanged(nameof(BuildWaitingReason));
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void FinishFlow()
    {
        // R9.1: the How Paarde works card stops showing on its own once a spec is all the way through.
        _ = _localSettingsService.SaveSettingAsync(FlowSettingsKeys.HasCompletedFirstSpec, true);

        foreach (var step in Enum.GetValues<FlowStep>())
        {
            _done.Add(step);
        }

        CurrentStep = FlowStep.Done;
        RaiseStateChanged();
    }

    public void StartNewFlow()
    {
        _done.Clear();
        if (!string.IsNullOrWhiteSpace(WorkingDirectoryPath))
        {
            _done.Add(FlowStep.Folder);
        }

        RunNumber = 1;
        RoundGoal = null;
        GoTo(FlowStep.Spec, FlowEntryReason.Next);
    }

    public void SetActivePage(object? pageViewModel)
    {
        _pendingEntry = null;
        var page = pageViewModel as IFlowStepPage ?? (pageViewModel is null ? null : _adapterFactory.Create(pageViewModel, this));
        ActivePage = page;
        // A finished flow stays Done while its completion view (on the Git page) is showing.
        if (page != null && !(CurrentStep == FlowStep.Done && page.FlowStep == FlowStep.Git))
        {
            CurrentStep = page.FlowStep;
        }

        RaiseStateChanged();
    }

    private async Task LoadSavedWorkingDirectoryAsync()
    {
        try
        {
            var saved = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory);
            if (!string.IsNullOrWhiteSpace(saved) && string.IsNullOrWhiteSpace(WorkingDirectoryPath))
            {
                OnWorkingDirectoryChanged(saved);
                await _workModeLoad;
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            // Settings unreadable: the flow just starts with no folder.
            _logger.LogWarning(ex, "Couldn't read the saved project folder; starting with none.");
        }

        // specs/code-mode T3: no project to restore. The work mode still loads (with no folder), so it
        // reads the Code intro flag (R7.2).
        if (string.IsNullOrWhiteSpace(WorkingDirectoryPath) && _workMode is not null)
        {
            await _workMode.LoadForFolderAsync(null);
        }
    }

    private void OnWorkingDirectoryChanged(string path)
    {
        path ??= string.Empty;
        if (string.Equals(path, WorkingDirectoryPath, StringComparison.Ordinal))
        {
            return;
        }

        WorkingDirectoryPath = path;
        // specs/code-mode T3 (R2.2): each project opens in its own saved mode.
        _workModeLoad = _workMode?.LoadForFolderAsync(path) ?? Task.CompletedTask;
        _done.Clear();
        RunNumber = 1;
        RoundGoal = null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _done.Add(FlowStep.Folder);
        }

        RaiseStateChanged();
    }

    private bool MarkDone(FlowStep step) => _done.Add(step);

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}
