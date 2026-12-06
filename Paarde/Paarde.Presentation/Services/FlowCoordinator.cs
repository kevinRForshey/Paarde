using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Services;

// Epic 35 R2 (specs/guided-flow design.md "Coordinator"). Until Epics 33/34 add the Specs and
// Implement pages, the steps map onto today's pages: Folder = Home, Spec = ToDo,
// Implement = Compose (+ Review), Test = Test, Git = Git.
public sealed partial class FlowCoordinator : ObservableObject, IFlowCoordinator
{
    public static readonly TimeSpan AutoAdvanceNoticeDuration = TimeSpan.FromSeconds(10);

    private static readonly Dictionary<FlowStep, string> StepPageKeys = new()
    {
        [FlowStep.Folder] = typeof(MainViewModel).FullName!,
        [FlowStep.Spec] = typeof(SpecTodoViewModel).FullName!,
        [FlowStep.Implement] = typeof(PromptViewModel).FullName!,
        [FlowStep.Test] = typeof(TestViewModel).FullName!,
        [FlowStep.Git] = typeof(GitViewModel).FullName!,
    };

    private readonly INavigationService _navigationService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly IFlowPageAdapterFactory _adapterFactory;
    private readonly HashSet<FlowStep> _done = [];
    private IUiTimer? _noticeTimer;
    private string? _activePageKey;
    private (string PageKey, FlowStep Step)? _undoTarget;
    private (string PageKey, FlowEntryReason Reason)? _pendingEntry;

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

    [ObservableProperty]
    private string? autoAdvanceNotice;

    public event EventHandler? StateChanged;

    public FlowCoordinator(
        INavigationService navigationService,
        IWorkingDirectoryContext workingDirectoryContext,
        ILocalSettingsService localSettingsService,
        IUiDispatcher uiDispatcher,
        IFlowPageAdapterFactory adapterFactory)
    {
        _navigationService = navigationService;
        _localSettingsService = localSettingsService;
        _uiDispatcher = uiDispatcher;
        _adapterFactory = adapterFactory;

        workingDirectoryContext.Changed += OnWorkingDirectoryChanged;
        if (!string.IsNullOrWhiteSpace(workingDirectoryContext.CurrentPath))
        {
            OnWorkingDirectoryChanged(workingDirectoryContext.CurrentPath);
        }
        else
        {
            _ = LoadSavedWorkingDirectoryAsync();
        }

        _adapterFactory.Initialize(this);
    }

    public static string PageKeyFor(FlowStep step) => StepPageKeys[step];

    public static string DisplayName(FlowStep step) => step switch
    {
        FlowStep.Folder => "Folder",
        FlowStep.Spec => "Spec",
        FlowStep.Implement => "Implement",
        FlowStep.Test => "Test",
        FlowStep.Git => "Git",
        _ => "Done",
    };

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

        return GetBlockedReason(step) != null ? StepState.Blocked : StepState.Upcoming;
    }

    public string? GetBlockedReason(FlowStep step) =>
        step is FlowStep.Folder or FlowStep.Done || !string.IsNullOrWhiteSpace(WorkingDirectoryPath)
            ? null
            : "Open a folder first.";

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
        if (reason != FlowEntryReason.User)
        {
            DismissAutoAdvanceNotice();
        }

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

    public void StartNextRun(FlowEntryReason reason)
    {
        RunNumber++;
        _done.Remove(FlowStep.Implement);
        _done.Remove(FlowStep.Test);
        _done.Remove(FlowStep.Git);
        _done.Remove(FlowStep.Done);
        GoTo(FlowStep.Implement, reason);
    }

    public void ReworkSpec()
    {
        _done.Remove(FlowStep.Spec);
        _done.Remove(FlowStep.Implement);
        _done.Remove(FlowStep.Test);
        _done.Remove(FlowStep.Git);
        _done.Remove(FlowStep.Done);
        GoTo(FlowStep.Spec, FlowEntryReason.Rework);
    }

    public void FinishFlow()
    {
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
        GoTo(FlowStep.Spec, FlowEntryReason.Next);
    }

    public async Task<bool> AutoAdvanceAsync(FlowStep step, FlowEntryReason reason, string notice)
    {
        if (!await IsAutoAdvanceEnabledAsync())
        {
            return false;
        }

        var undo = _activePageKey != null ? (_activePageKey, CurrentStep) : ((string, FlowStep)?)null;
        if (!GoTo(step, reason))
        {
            return false;
        }

        _undoTarget = undo;
        AutoAdvanceNotice = notice;
        _noticeTimer?.Stop();
        _noticeTimer = _uiDispatcher.CreateTimer(AutoAdvanceNoticeDuration, DismissAutoAdvanceNotice);
        _noticeTimer.Start();
        return true;
    }

    public void UndoAutoAdvance()
    {
        if (_undoTarget is { } target)
        {
            DismissAutoAdvanceNotice();
            GoToPage(target.PageKey, target.Step, FlowEntryReason.Back);
        }
    }

    public void DismissAutoAdvanceNotice()
    {
        _noticeTimer?.Stop();
        _noticeTimer = null;
        _undoTarget = null;
        AutoAdvanceNotice = null;
    }

    public void SetActivePage(object? pageViewModel)
    {
        _activePageKey = pageViewModel?.GetType().FullName;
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

    private async Task<bool> IsAutoAdvanceEnabledAsync()
    {
        var saved = await _localSettingsService.ReadSettingAsync<bool?>(FlowSettingsKeys.AutoAdvance);
        if (saved.HasValue)
        {
            return saved.Value;
        }

        var mode = await _localSettingsService.ReadSettingAsync<InterfaceMode?>(InterfaceModeSettingsKeys.Mode) ?? InterfaceMode.EditorFocused;
        return mode == InterfaceMode.FlowWizard;
    }

    private async Task LoadSavedWorkingDirectoryAsync()
    {
        try
        {
            var saved = await _localSettingsService.ReadSettingAsync<string>(WorkingDirectorySettingsKeys.WorkingDirectory);
            if (!string.IsNullOrWhiteSpace(saved) && string.IsNullOrWhiteSpace(WorkingDirectoryPath))
            {
                OnWorkingDirectoryChanged(saved);
            }
        }
        catch (Exception)
        {
            // Settings unreadable: the flow just starts with no folder.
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
        _done.Clear();
        RunNumber = 1;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _done.Add(FlowStep.Folder);
        }

        RaiseStateChanged();
    }

    private bool MarkDone(FlowStep step) => _done.Add(step);

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}
