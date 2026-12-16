using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.ViewModels;

// Epic 35 R6: the Save step. Drafts a commit message from the spec and saves everything with one
// button (stage all + commit). The file list, diff, staging and branch tools stay hidden under
// "Show details". Finishing offers Next spec or Done.
public sealed partial class GitViewModel : ObservableObject, IFlowStepPage, INavigationAware
{
    private const int MaxDiffLines = 4000;

    private readonly IGitService _git;
    private readonly IFlowCoordinator _coordinator;
    private readonly IDialogService _dialogService;
    private readonly ILocalSettingsService _settings;
    private readonly IFlowSpecSource _spec;
    private readonly IPromptLauncher? _promptLauncher;
    private string _lastTemplate = string.Empty;
    private bool _committedThisFlow;
    private bool _hasCommits;
    private int _diffRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRepository), nameof(ShowRepository))]
    private bool isRepository;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRepository))]
    private bool isLoaded;

    [ObservableProperty]
    private bool isBusy;

    // The shell's spinner shows while this runs (IBackgroundActivity).
    private readonly IBackgroundActivity? _activity;
    private IDisposable? _activityToken;

    partial void OnIsBusyChanged(bool value) => _activityToken = _activity.Follow(_activityToken, value, "Running git…");

    [ObservableProperty]
    private string branchName = string.Empty;

    [ObservableProperty]
    private string upstreamText = string.Empty;

    [ObservableProperty]
    private bool hasUpstream;

    [ObservableProperty]
    private int ahead;

    [ObservableProperty]
    private int behind;

    [ObservableProperty]
    private string branchSuggestion = string.Empty;

    [ObservableProperty]
    private bool canSuggestBranch;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private string commitMessage = string.Empty;

    [ObservableProperty]
    private string subjectLengthText = string.Empty;

    [ObservableProperty]
    private bool subjectTooLong;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStatusError), nameof(ShowStatusSuccess))]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStatusError), nameof(ShowStatusSuccess))]
    private bool statusIsError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private int stagedCount;

    [ObservableProperty]
    private string changesSummary = string.Empty;

    [ObservableProperty]
    private GitChangeRowViewModel? selectedChange;

    [ObservableProperty]
    private string diffHeader = string.Empty;

    [ObservableProperty]
    private bool canPush;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRepository), nameof(ShowRepository))]
    private bool isFinished;

    [ObservableProperty]
    private string finishedSummary = string.Empty;

    [ObservableProperty]
    private string flowPrimaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? flowPrimaryCommand;

    [ObservableProperty]
    private bool flowPrimaryIsNavigationOnly;

    [ObservableProperty]
    private string? flowStatus;

    [ObservableProperty]
    private string? flowInstruction;

    [ObservableProperty]
    private string? flowHelp;

    [ObservableProperty]
    private bool flowPrimaryPulse;

    // The file list, diff, staging and branch tools ("Show details").
    [ObservableProperty]
    private bool showDetails;

    public ObservableCollection<GitChangeRowViewModel> Changes { get; } = new();

    public ObservableCollection<DiffLine> DiffLines { get; } = new();

    public bool IsNotRepository => IsLoaded && !IsRepository && !IsFinished;

    public bool ShowRepository => IsRepository && !IsFinished;

    public bool ShowSaveCard => IsRepository && !IsFinished && Changes.Count > 0;

    public bool ShowNothingToSave => IsRepository && !IsFinished && IsLoaded && Changes.Count == 0;

    public string DetailsToggleLabel => ShowDetails ? "Hide details" : $"Show details ({Changes.Count} file{(Changes.Count == 1 ? "" : "s")})";

    public bool ShowStatusError => StatusIsError && StatusMessage.Length > 0;

    public bool ShowStatusSuccess => !StatusIsError && StatusMessage.Length > 0;

    public FlowStep FlowStep => FlowStep.Git;

    private readonly ILogger<GitViewModel> _logger;

    private readonly CodeReviewViewModel? _codeReview;

    private readonly IFlowUndoService? _undo;

    public GitViewModel(IGitService git, IFlowCoordinator coordinator, IDialogService dialogService, ILocalSettingsService settings, IFlowSpecSource spec, CodeReviewViewModel? codeReview = null, ILogger<GitViewModel>? logger = null, IPromptLauncher? promptLauncher = null, IFlowUndoService? undo = null, IBackgroundActivity? activity = null)
    {
        _undo = undo;
        _activity = activity;
        _codeReview = codeReview;
        _logger = logger ?? NullLogger<GitViewModel>.Instance;
        _git = git;
        _coordinator = coordinator;
        _dialogService = dialogService;
        _settings = settings;
        _spec = spec;
        _promptLauncher = promptLauncher;
        coordinator.StateChanged += (_, _) => OnFlowStateChanged();
        Changes.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ShowSaveCard));
            OnPropertyChanged(nameof(ShowNothingToSave));
            OnPropertyChanged(nameof(DetailsToggleLabel));
        };
        UpdatePrimary();
    }

    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            await RefreshAsync();
        }
        // Boundary: git runs as an external process and can fail in many ways. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reading the repository failed.");
            SetStatus($"Couldn't read the repository: {ex.Message}", isError: true);
        }
    }

    public void OnNavigatedFrom()
    {
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var directory = _coordinator.WorkingDirectoryPath;
        var state = await _git.GetStateAsync(directory);
        IsRepository = state.IsRepository;
        IsLoaded = true;
        _hasCommits = state.HasCommits;
        BranchName = state.IsDetached ? "(detached HEAD)" : state.BranchName ?? "(no branch)";
        HasUpstream = state.Upstream != null;
        Ahead = state.Ahead;
        Behind = state.Behind;
        UpstreamText = state.Upstream is null
            ? "Not published yet"
            : $"{state.Upstream} · {state.Ahead} ahead, {state.Behind} behind";
        CanPush = state.IsRepository && !state.IsDetached && state.BranchName != null && state.HasCommits
            && (state.Upstream is null || state.Ahead > 0);

        var selectedPath = SelectedChange?.Path;
        Changes.Clear();
        foreach (var change in state.Changes.OrderBy(c => c.Path, StringComparer.OrdinalIgnoreCase))
        {
            Changes.Add(new GitChangeRowViewModel(change, SetStagedAsync));
        }

        StagedCount = state.StagedCount;
        ChangesSummary = Changes.Count == 0
            ? "No changes. The working tree is clean."
            : $"{Changes.Count} changed file(s), {StagedCount} staged.";
        SelectedChange = Changes.FirstOrDefault(c => c.Path == selectedPath) ?? Changes.FirstOrDefault();

        await UpdateBranchSuggestionAsync(state);
        UpdateTemplateMessage();
        UpdatePrimary();
    }

    [RelayCommand]
    private async Task InitRepositoryAsync()
    {
        await RunAsync(() => _git.InitAsync(_coordinator.WorkingDirectoryPath), "Initialized a git repository.");
    }

    [RelayCommand]
    private async Task StageAllAsync()
    {
        var paths = Changes.Where(c => !c.IsStaged || c.Change.HasUnstagedChanges).Select(c => c.Path).ToList();
        await RunAsync(() => _git.StageAsync(_coordinator.WorkingDirectoryPath, paths), $"Staged {paths.Count} file(s).");
    }

    [RelayCommand]
    private async Task UnstageAllAsync()
    {
        var paths = Changes.Where(c => c.IsStaged).Select(c => c.Path).ToList();
        await RunAsync(() => _git.UnstageAsync(_coordinator.WorkingDirectoryPath, paths, _hasCommits), $"Unstaged {paths.Count} file(s).");
    }

    [RelayCommand]
    private async Task CreateBranchAsync()
    {
        var name = BranchSuggestion.Trim();
        await RunAsync(() => _git.CreateBranchAsync(_coordinator.WorkingDirectoryPath, name), $"Created and switched to {name}.");
    }

    [RelayCommand]
    private void ResetMessage()
    {
        _lastTemplate = BuildTemplate();
        CommitMessage = _lastTemplate;
    }

    [RelayCommand(CanExecute = nameof(CanCommit))]
    private async Task CommitAsync()
    {
        var staged = StagedCount;
        var result = await RunAsync(() => _git.CommitAsync(_coordinator.WorkingDirectoryPath, CommitMessage.Trim() + "\n"),
            $"Committed {staged} file(s).");
        if (result?.Succeeded == true)
        {
            _codeReview?.MarkCommitted();
            _undo?.Clear(); // specs/ease-of-use R3.5: committed work is undone with git, not here.
            _committedThisFlow = true;
            _lastTemplate = string.Empty;
            CommitMessage = string.Empty;
            UpdatePrimary();
        }
    }

    private bool CanCommit() => StagedCount > 0 && !string.IsNullOrWhiteSpace(CommitMessage);

    // The one big button: stage every change and commit it with the drafted message.
    [RelayCommand]
    private async Task SaveWorkAsync()
    {
        if (string.IsNullOrWhiteSpace(CommitMessage))
        {
            SetStatus("Write a short message saying what changed, then save.", isError: true);
            return;
        }

        var unstaged = Changes.Where(c => !c.IsStaged || c.Change.HasUnstagedChanges).Select(c => c.Path).ToList();
        if (unstaged.Count > 0)
        {
            var staged = await RunAsync(() => _git.StageAsync(_coordinator.WorkingDirectoryPath, unstaged), null);
            if (staged?.Succeeded != true)
            {
                return;
            }
        }

        var count = StagedCount;
        var result = await RunAsync(() => _git.CommitAsync(_coordinator.WorkingDirectoryPath, CommitMessage.Trim() + "\n"),
            $"Saved {count} file{(count == 1 ? "" : "s")}.");
        if (result?.Succeeded == true)
        {
            _codeReview?.MarkCommitted();
            _undo?.Clear(); // specs/ease-of-use R3.5: committed work is undone with git, not here.
            _committedThisFlow = true;
            _lastTemplate = string.Empty;
            CommitMessage = string.Empty;
            UpdatePrimary();
        }
    }

    [RelayCommand]
    private void ToggleDetails() => ShowDetails = !ShowDetails;

    partial void OnShowDetailsChanged(bool value) => OnPropertyChanged(nameof(DetailsToggleLabel));

    [RelayCommand]
    private async Task PushAsync()
    {
        var target = HasUpstream ? UpstreamText.Split(' ')[0] : "origin";
        var confirmed = await _dialogService.ConfirmAsync(
            "Flow_PushTitle".Resolve(),
            string.Format("Flow_PushMessage".Resolve(), BranchName, target),
            "Flow_PushConfirm".Resolve(),
            "Flow_Cancel".Resolve());
        if (!confirmed)
        {
            return;
        }

        var result = await RunAsync(() => _git.PushAsync(_coordinator.WorkingDirectoryPath, BranchName, HasUpstream), $"Pushed {BranchName}.");
        if (result is { Succeeded: false } && result.Message.Contains("Authentication", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(result.Message + " Sign in from the Terminal page (for example with your git credential helper), then push again.", isError: true);
        }
    }

    [RelayCommand]
    private void FinishFlow()
    {
        var done = _spec.GetDoneItemTitles().Count;
        FinishedSummary = $"Finished {(_spec.OpenSpecDisplayName ?? "the flow")} in {_coordinator.RunNumber} run(s)"
            + (done > 0 ? $", {done} spec item(s) done" : string.Empty)
            + (_committedThisFlow ? ", committed." : ".");
        _coordinator.FinishFlow();
    }

    // One task per run: after saving a task, the next open task is built in a new round of the
    // same spec (the Build step loads it), rather than going back to the Spec step.
    [RelayCommand]
    private void BuildNextTask()
    {
        var next = _spec.GetOpenTasks().FirstOrDefault();
        _promptLauncher?.LoadLaunchRequest(FlowPrompts.NextTaskRequest(_coordinator.WorkingDirectoryPath));
        _coordinator.StartNextRun(FlowEntryReason.Next, next is null ? "building the next task" : $"building {FlowPrompts.SummaryLine(next)}");
    }

    [RelayCommand]
    private void StartNextSpec()
    {
        _committedThisFlow = false;
        _coordinator.StartNewFlow();
    }

    [RelayCommand]
    private void BackToHome() => _coordinator.GoTo(FlowStep.Folder, FlowEntryReason.User);

    partial void OnCommitMessageChanged(string value)
    {
        var subject = value.Split('\n')[0].TrimEnd('\r');
        SubjectTooLong = subject.Length > CommitMessageTemplate.SubjectLimit;
        SubjectLengthText = $"Subject: {subject.Length}/{CommitMessageTemplate.SubjectLimit}";
        UpdatePrimary();
    }

    partial void OnSelectedChangeChanged(GitChangeRowViewModel? value) => _ = LoadDiffAsync(value);

    private async Task SetStagedAsync(GitChangeRowViewModel row, bool stage)
    {
        var paths = new[] { row.Path };
        await RunAsync(() => stage
            ? _git.StageAsync(_coordinator.WorkingDirectoryPath, paths)
            : _git.UnstageAsync(_coordinator.WorkingDirectoryPath, paths, _hasCommits), null);
    }

    // Runs one git operation, reports the outcome and refreshes. Returns null if another is running.
    private async Task<GitResult?> RunAsync(Func<Task<GitResult>> operation, string? successMessage)
    {
        if (IsBusy)
        {
            return null;
        }

        IsBusy = true;
        try
        {
            var result = await operation();
            if (result.Succeeded)
            {
                if (successMessage != null)
                {
                    SetStatus(successMessage, isError: false);
                }
            }
            else
            {
                SetStatus(string.IsNullOrWhiteSpace(result.Message) ? "git reported an error." : result.Message, isError: true);
            }

            await RefreshAsync();
            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDiffAsync(GitChangeRowViewModel? row)
    {
        var request = ++_diffRequest;
        DiffLines.Clear();
        if (row is null)
        {
            DiffHeader = string.Empty;
            return;
        }

        DiffHeader = row.Change.OriginalPath is { } original ? $"{original} → {row.Path}" : row.Path;
        var head = row.IsUntracked ? null : await _git.GetHeadContentAsync(_coordinator.WorkingDirectoryPath, row.Path);
        string current;
        try
        {
            var fullPath = Path.Combine(_coordinator.WorkingDirectoryPath, row.Path);
            current = File.Exists(fullPath) ? await File.ReadAllTextAsync(fullPath) : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            current = string.Empty;
        }

        if (request != _diffRequest)
        {
            return;
        }

        var lines = DiffBuilder.BuildLineDiff(head ?? string.Empty, current);
        var hunks = DiffBuilder.GroupIntoHunks(lines);
        var shown = 0;
        foreach (var hunk in hunks)
        {
            if (shown > 0)
            {
                DiffLines.Add(new DiffLine(DiffLineKind.Unchanged, "⋯"));
            }

            foreach (var line in hunk.Lines)
            {
                if (++shown > MaxDiffLines)
                {
                    DiffLines.Add(new DiffLine(DiffLineKind.Unchanged, "(diff truncated)"));
                    return;
                }

                DiffLines.Add(line);
            }
        }

        if (DiffLines.Count == 0)
        {
            DiffLines.Add(new DiffLine(DiffLineKind.Unchanged, "(no text changes)"));
        }
    }

    private async Task UpdateBranchSuggestionAsync(GitRepositoryState state)
    {
        var pattern = await _settings.ReadSettingAsync<string>(FlowSettingsKeys.BranchNamePattern);
        BranchSuggestion = CommitMessageTemplate.BranchName(pattern, _spec.OpenSpecDisplayName, DateOnly.FromDateTime(DateTime.Now), _coordinator.RunNumber);

        // Offer a branch when working on the default branch (or detached), not on a topic branch.
        CanSuggestBranch = state.IsRepository && state.HasCommits && BranchSuggestion != state.BranchName
            && (state.IsDetached || state.BranchName is "main" or "master" or "develop" or "trunk");
    }

    // Keeps the message in step with the spec until the user edits it.
    private void UpdateTemplateMessage()
    {
        if (CommitMessage.Length == 0 || CommitMessage == _lastTemplate)
        {
            _lastTemplate = BuildTemplate();
            CommitMessage = StagedCount > 0 || Changes.Count > 0 ? _lastTemplate : string.Empty;
        }
    }

    // specs/enforced-code-review R7.3: the review trailer goes last, after a blank line.
    private string BuildTemplate()
    {
        var message = CommitMessageTemplate.Build(_spec.OpenSpecDisplayName, _spec.GetDoneItemTitles(), _coordinator.RunNumber);
        return _codeReview?.PendingCommitTrailer is { } trailer ? $"{message.TrimEnd()}\n\n{trailer}" : message;
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }

    partial void OnIsLoadedChanged(bool value) => OnPropertyChanged(nameof(ShowNothingToSave));

    partial void OnIsRepositoryChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowSaveCard));
        OnPropertyChanged(nameof(ShowNothingToSave));
    }

    partial void OnIsFinishedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowSaveCard));
        OnPropertyChanged(nameof(ShowNothingToSave));
    }

    private void OnFlowStateChanged()
    {
        var finished = _coordinator.CurrentStep == FlowStep.Done;
        if (finished != IsFinished)
        {
            IsFinished = finished;
            UpdatePrimary();
        }
    }

    // Open spec tasks remain, so the primary builds the next one and Finish is the secondary button.
    public bool HasOpenTasks { get; private set; }

    private void UpdatePrimary()
    {
        var hasOpen = _spec.OpenSpecPath is not null && _spec.GetOpenTasks().Count > 0;
        if (hasOpen != HasOpenTasks)
        {
            HasOpenTasks = hasOpen;
            OnPropertyChanged(nameof(HasOpenTasks));
        }

        FlowPrimaryIsNavigationOnly = false;
        FlowPrimaryPulse = false;
        if (IsFinished)
        {
            (FlowPrimaryLabel, FlowPrimaryCommand) = ("Next spec →", StartNextSpecCommand);
            FlowPrimaryIsNavigationOnly = true;
            FlowInstruction = "All done.";
            FlowHelp = FinishedSummary.Length > 0 ? FinishedSummary : "Start the next spec when you're ready.";
        }
        else if (!IsLoaded)
        {
            (FlowPrimaryLabel, FlowPrimaryCommand) = ("Refresh", RefreshCommand);
            FlowInstruction = "Save your work.";
            FlowHelp = "Reading the project…";
        }
        else if (!IsRepository)
        {
            (FlowPrimaryLabel, FlowPrimaryCommand) = ("Initialize a git repository", InitRepositoryCommand);
            FlowInstruction = "This project isn't using git yet.";
            FlowHelp = "Git keeps a history of your work, so you can always go back to an earlier version.";
        }
        else if (Changes.Count > 0)
        {
            var count = Changes.Count;
            (FlowPrimaryLabel, FlowPrimaryCommand) = ($"Save {count} file{(count == 1 ? "" : "s")}", SaveWorkCommand);
            FlowInstruction = "Save your work.";
            FlowHelp = "We wrote a message describing the change from your spec. Edit it if you like, then save.";
        }
        else if (HasOpenTasks && _spec.GetOpenTasks().Count is var open)
        {
            (FlowPrimaryLabel, FlowPrimaryCommand) = ("Build the next task →", BuildNextTaskCommand);
            FlowPrimaryPulse = _committedThisFlow;
            FlowInstruction = _committedThisFlow ? "Your work is saved." : "There's nothing new to save.";
            FlowHelp = $"{open} task{(open == 1 ? " is" : "s are")} still open in this spec. Or finish this spec for now and come back later.";
        }
        else
        {
            (FlowPrimaryLabel, FlowPrimaryCommand) = ("Finish ✓", FinishFlowCommand);
            FlowPrimaryPulse = _committedThisFlow;
            FlowInstruction = _committedThisFlow ? "Your work is saved." : "There's nothing new to save.";
            FlowHelp = _committedThisFlow
                ? (CanPush ? "You can push it to share it, or finish now and push later." : "Finish to wrap up this spec.")
                : "Finish to wrap up this spec.";
        }

        FlowStatus = FlowHelp;
    }
}

public sealed partial class GitChangeRowViewModel : ObservableObject
{
    private readonly Func<GitChangeRowViewModel, bool, Task> _setStaged;
    private bool _suppress;

    [ObservableProperty]
    private bool isStaged;

    public GitChangeRowViewModel(GitChange change, Func<GitChangeRowViewModel, bool, Task> setStaged)
    {
        Change = change;
        _setStaged = setStaged;
        _suppress = true;
        IsStaged = change.IsStaged;
        _suppress = false;
    }

    public GitChange Change { get; }

    public string Path => Change.Path;

    public string FileName => System.IO.Path.GetFileName(Change.Path);

    public string Directory => System.IO.Path.GetDirectoryName(Change.Path)?.Replace('\\', '/') ?? string.Empty;

    public string StatusLetter => Change.StatusLetter;

    public bool IsUntracked => Change.IsUntracked;

    public bool IsPartiallyStaged => Change.IsStaged && Change.HasUnstagedChanges;

    partial void OnIsStagedChanged(bool value)
    {
        if (!_suppress)
        {
            _ = _setStaged(this, value);
        }
    }
}
