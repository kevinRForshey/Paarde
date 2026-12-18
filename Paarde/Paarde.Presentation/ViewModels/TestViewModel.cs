using Paarde.Core.Specs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels;

// Epic 35 R5: the Test step. Runs the checks as soon as you arrive, then recommends one way
// forward as the footer's big button (fix it, build what's left, update the spec, or save your
// work); the other choices sit under "Other options". With no checks set up yet, it suggests
// commands for the project (dotnet test, npm test…) right here instead of sending you to Settings.
public sealed partial class TestViewModel : ObservableObject, IFlowStepPage, INavigationAware
{
    private readonly IFlowCoordinator _coordinator;
    private readonly IBuildTestRunner _runner;
    private readonly ILocalSettingsService _settings;
    private readonly IFlowSpecSource _spec;
    private readonly IPromptLauncher _promptLauncher;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly IPromptResultStore _results;
    private CancellationTokenSource? _runCancellation;
    private int _checksRunForRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunChecksCommand), nameof(CancelChecksCommand))]
    private bool isRunning;

    // The shell's spinner shows while this runs (IBackgroundActivity).
    private readonly IBackgroundActivity? _activity;
    private IDisposable? _activityToken;

    partial void OnIsRunningChanged(bool value) => _activityToken = _activity.Follow(_activityToken, value, "Running checks…");

    [ObservableProperty]
    private bool hasChecks;

    [ObservableProperty]
    private bool hasRunThisRun;

    // specs/spec-closed-loop T21: set after every check run, cancelled ones included; Verify reads it.
    [ObservableProperty]
    private CheckRunSummary? lastCheckRun;

    partial void OnLastCheckRunChanged(CheckRunSummary? value)
    {
        if (Verify is not null)
        {
            Verify.CheckRun = value;
        }
    }

    // specs/spec-closed-loop T25: the Verify card, under the completion claims. Null in tests that don't need it.
    public VerifySpecViewModel? Verify { get; }

    private readonly TimeProvider _time;

    [ObservableProperty]
    private string checksSummary = string.Empty;

    [ObservableProperty]
    private FlowOutcome? outcome;

    [ObservableProperty]
    private string outcomeTitle = string.Empty;

    [ObservableProperty]
    private string outcomeReason = string.Empty;

    [ObservableProperty]
    private bool hasOutcome;

    [ObservableProperty]
    private string openItemsText = string.Empty;

    [ObservableProperty]
    private bool hasOpenItems;

    [ObservableProperty]
    private bool specNeedsRework;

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

    // Inline checks setup (no checks configured yet).
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveChecksCommand))]
    private string setupBuildCommand = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveChecksCommand))]
    private string setupTestCommand = string.Empty;

    [ObservableProperty]
    private string setupHint = string.Empty;

    // specs/ease-of-use R5.3: nothing detected and nothing saved.
    [ObservableProperty]
    private bool isUnrecognized;

    public const string UnrecognizedText = "Paarde doesn't recognize this kind of project. Type the commands you use, or leave both empty to skip checks.";

    private bool SetupIsEmpty => string.IsNullOrWhiteSpace(SetupBuildCommand) && string.IsNullOrWhiteSpace(SetupTestCommand);

    // The primary follows the fields: Skip checks → while both are empty.
    partial void OnSetupBuildCommandChanged(string value) => UpdateSetupPrimary();

    partial void OnSetupTestCommandChanged(string value) => UpdateSetupPrimary();

    private void UpdateSetupPrimary()
    {
        if (!HasChecks && !IsRunning)
        {
            UpdatePrimary();
        }
    }

    // R5.3: with nothing to run, carry on to Save; the timeline says nothing was tested.
    [RelayCommand]
    private void SkipChecks()
    {
        Timeline.Insert(0, $"Run {_coordinator.RunNumber} · nothing was tested (no checks set up)");
        _coordinator.CompleteStep(FlowStep.Test);
        _coordinator.GoTo(FlowStep.Git, FlowEntryReason.Next);
    }

    [ObservableProperty]
    private bool showOtherOptions;

    public ObservableCollection<SuggestedChecks> Suggestions { get; } = new();

    public ObservableCollection<FlowOption> OtherOptions { get; } = new();

    public bool HasOtherOptions => OtherOptions.Count > 0;

    public bool ShowSetup => !HasChecks;

    public ObservableCollection<CheckRowViewModel> Checks { get; } = new();

    public ObservableCollection<string> OpenItems { get; } = new();

    public ObservableCollection<string> Timeline { get; } = new();

    public FlowStep FlowStep => FlowStep.Test;

    // specs/sdd-workflow T21: the tasks the agent says it finished, to confirm or dismiss.
    public CompletionClaimsViewModel Claims { get; }

    private readonly ILogger<TestViewModel> _logger;

    public TestViewModel(
        IFlowCoordinator coordinator,
        IBuildTestRunner runner,
        ILocalSettingsService settings,
        IFlowSpecSource spec,
        IPromptLauncher promptLauncher,
        IDialogService dialogService,
        INavigationService navigationService,
        IPromptResultStore results,
        ILogger<TestViewModel>? logger = null,
        IFlowUndoService? undo = null,
        IBackgroundActivity? activity = null,
        TimeProvider? time = null,
        VerifySpecViewModel? verify = null)
    {
        Verify = verify;
        _logger = logger ?? NullLogger<TestViewModel>.Instance;
        _time = time ?? TimeProvider.System;
        _undo = undo;
        _activity = activity;
        if (undo is not null)
        {
            undo.Changed += (_, _) => UpdatePrimary();
        }

        _coordinator = coordinator;
        _runner = runner;
        _settings = settings;
        _spec = spec;
        _promptLauncher = promptLauncher;
        _dialogService = dialogService;
        _navigationService = navigationService;
        _results = results;
        Claims = new CompletionClaimsViewModel(spec);
        Claims.Changed += (_, _) => OnClaimsChanged();
        coordinator.StateChanged += (_, _) => OnRunNumberMaybeChanged();
        OtherOptions.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasOtherOptions));
        UpdateOutcome();
    }

    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            await ArriveAsync(_coordinator.EntryReasonFor(typeof(TestViewModel).FullName!));
        }
        // Boundary: arriving reads settings, specs and project files. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Loading the Test step failed.");
            ChecksSummary = $"Couldn't load the checks: {ex.Message}";
        }
    }

    public void OnNavigatedFrom()
    {
    }

    // Loads the checks and spec state, then (Settings ▸ Flow ▸ Run checks on arrival) runs the checks
    // when you arrive from Build or Continue (not when peeking via the step map or Back) and they
    // haven't run for this round yet.
    public async Task ArriveAsync(FlowEntryReason? reason = null)
    {
        reason ??= _coordinator.EntryReasonFor(typeof(TestViewModel).FullName!);
        if (IsRunning)
        {
            return;
        }

        await LoadChecksAsync();
        Claims.Load(_results.CompletedTasks);
        RefreshOpenItems();
        UpdateOutcome();

        var runOnArrival = await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.RunChecksOnArrival) ?? true;
        if (runOnArrival && HasChecks && _checksRunForRun != _coordinator.RunNumber
            && reason is FlowEntryReason.Next or FlowEntryReason.AfterApply)
        {
            await RunChecksAsync();
        }
    }

    public async Task LoadChecksAsync()
    {
        var checks = await FlowCheckSettings.LoadAsync(_settings);

        // Keep the rows (and their results) when the configured checks haven't changed.
        if (!Checks.Select(c => c.Check).SequenceEqual(checks))
        {
            Checks.Clear();
            foreach (var check in checks)
            {
                Checks.Add(new CheckRowViewModel(check));
            }

            if (_checksRunForRun == _coordinator.RunNumber)
            {
                _checksRunForRun = 0;
            }
        }

        HasChecks = Checks.Count > 0;
        HasRunThisRun = _checksRunForRun == _coordinator.RunNumber;
        if (!HasChecks)
        {
            ChecksSummary = "No checks are set up yet.";
            LoadSuggestions();
        }
        else if (!HasRunThisRun)
        {
            ChecksSummary = $"{Checks.Count} check(s) ready to run.";
        }
    }

    public static IReadOnlyList<FlowCheck> ParseAdditionalChecks(string? text) => FlowCheckSettings.ParseAdditionalChecks(text);

    [RelayCommand(CanExecute = nameof(CanRunChecks))]
    private async Task RunChecksAsync()
    {
        if (string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath) || Checks.Count == 0)
        {
            return;
        }

        var timeoutSeconds = (int)(await FlowCheckSettings.TimeoutAsync(_settings)).TotalSeconds;
        var keepGoing = await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.KeepGoingAfterFailure) ?? false;

        _runCancellation = new CancellationTokenSource();
        IsRunning = true;
        foreach (var row in Checks)
        {
            row.Reset();
        }

        UpdatePrimary();
        var stop = false;
        try
        {
            for (var i = 0; i < Checks.Count; i++)
            {
                var row = Checks[i];
                if (stop)
                {
                    row.SetState(CheckState.Skipped);
                    continue;
                }

                ChecksSummary = $"Running check {i + 1} of {Checks.Count}: {row.Name}…";
                FlowStatus = ChecksSummary;
                row.SetState(CheckState.Running);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_runCancellation.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    var result = await _runner.RunAsync(row.Command, _coordinator.WorkingDirectoryPath, timeout.Token);
                    row.SetResult(result);
                }
                catch (OperationCanceledException)
                {
                    var cancelled = _runCancellation.IsCancellationRequested;
                    row.SetState(cancelled ? CheckState.Cancelled : CheckState.TimedOut);
                    if (!cancelled)
                    {
                        row.Excerpt = $"Timed out after {timeoutSeconds} second(s).";
                    }

                    stop |= cancelled;
                }
                // Boundary: the user's own build/test command runs as an external process. Logged, and shown on the page.
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Running a check command failed.");
                    row.SetState(CheckState.Failed);
                    row.Excerpt = $"Couldn't run the command: {ex.Message}";
                }

                if (row.IsFailed && !keepGoing)
                {
                    stop = true;
                }
            }
        }
        finally
        {
            IsRunning = false;
            _runCancellation.Dispose();
            _runCancellation = null;
        }

        _checksRunForRun = _coordinator.RunNumber;
        HasRunThisRun = true;
        var passed = Checks.Count(c => c.State == CheckState.Passed);
        var failed = Checks.FirstOrDefault(c => c.IsFailed);
        LastCheckRun = new CheckRunSummary(_time.GetUtcNow(), passed == Checks.Count, passed, Checks.Count);
        ChecksSummary = failed is null
            ? $"All {Checks.Count} check(s) passed."
            : $"{failed.Name} {failed.StateText.ToLowerInvariant()}. {passed} of {Checks.Count} check(s) passed.";
        Timeline.Insert(0, $"Run {_coordinator.RunNumber} · {DateTime.Now.ToString("t", CultureInfo.CurrentCulture)} · {ChecksSummary}");

        RefreshOpenItems();
        UpdateOutcome();
    }

    private bool CanRunChecks() => !IsRunning;

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void CancelChecks() => _runCancellation?.Cancel();

    [RelayCommand]
    private void FixAndReimplement()
    {
        var failures = Checks.Where(c => c.IsFailed).Select(c => (c.Name, c.Excerpt)).ToList();
        if (failures.Count == 0)
        {
            // Nothing to fix: the Build step loads the next open task (one task per run).
            _promptLauncher.LoadLaunchRequest(FlowPrompts.NextTaskRequest(_coordinator.WorkingDirectoryPath));
            Timeline.Insert(0, $"Round {_coordinator.RunNumber} · sent back to build");
            _coordinator.StartNextRun(FlowEntryReason.Fix, "building the next task");
            return;
        }

        var prompt = FlowPrompts.Fix(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, failures, _spec.GetOpenTasks());
        var title = $"Fix {failures.Count} failed check{(failures.Count == 1 ? "" : "s")}";
        var items = failures.Select(f => $"{f.Name} failed: {FirstLine(f.Excerpt)}").ToList();
        _promptLauncher.LoadLaunchRequest(new PromptLaunchRequest(prompt, _coordinator.WorkingDirectoryPath, AutoRun: false, title, items));
        Timeline.Insert(0, $"Round {_coordinator.RunNumber} · sent back to fix");
        _coordinator.StartNextRun(FlowEntryReason.Fix, $"fixing {failures.Count} failed check{(failures.Count == 1 ? "" : "s")}");
    }

    [RelayCommand]
    private void NextRun()
    {
        // One task per run: the Build step loads the next open task when it opens.
        var next = _spec.GetOpenTasks().FirstOrDefault();
        _promptLauncher.LoadLaunchRequest(FlowPrompts.NextTaskRequest(_coordinator.WorkingDirectoryPath));
        Timeline.Insert(0, $"Round {_coordinator.RunNumber} · on to the next task");
        _coordinator.StartNextRun(FlowEntryReason.Next, next is null ? "building the next task" : $"building {FlowPrompts.SummaryLine(next)}");
    }

    [RelayCommand]
    private void ReworkSpec()
    {
        Timeline.Insert(0, $"Round {_coordinator.RunNumber} · back to the spec");
        SpecNeedsRework = false;
        var failed = Checks.Count(c => c.IsFailed);
        _coordinator.ReworkSpec(failed > 0 ? $"updating the spec after {failed} failed check{(failed == 1 ? "" : "s")}" : "updating the spec");
    }

    [RelayCommand]
    private async Task ContinueToGitAsync()
    {
        // Saving after a passing task, with later tasks still open, is the normal one-task-per-run
        // path, so only a failing (or unrun) result asks first.
        if (Outcome is not (FlowOutcome.ContinueToGit or FlowOutcome.NextRun))
        {
            var confirmed = await _dialogService.ConfirmAsync(
                "Flow_CommitAnywayTitle".Resolve(),
                "Flow_CommitAnywayMessage".Resolve(),
                "Flow_CommitAnywayConfirm".Resolve(),
                "Flow_Cancel".Resolve());
            if (!confirmed)
            {
                return;
            }
        }

        _coordinator.CompleteStep(FlowStep.Test);
        _coordinator.GoTo(FlowStep.Git, FlowEntryReason.Next);
    }

    [RelayCommand]
    private void ConfigureChecks() => _navigationService.NavigateTo(typeof(SettingsViewModel).FullName!);

    [RelayCommand]
    private void ToggleOtherOptions() => ShowOtherOptions = !ShowOtherOptions;

    [RelayCommand]
    private void UseSuggestion(SuggestedChecks? suggestion)
    {
        if (suggestion is null)
        {
            return;
        }

        SetupBuildCommand = suggestion.BuildCommand;
        SetupTestCommand = suggestion.TestCommand;
    }

    private bool CanSaveChecks() => !string.IsNullOrWhiteSpace(SetupBuildCommand) || !string.IsNullOrWhiteSpace(SetupTestCommand);

    // Saves the inline setup as the project's build/test commands (the same ones Settings edits),
    // then runs them.
    [RelayCommand(CanExecute = nameof(CanSaveChecks))]
    private async Task SaveChecksAsync()
    {
        await _settings.SaveSettingAsync(BuildTestSettingsKeys.BuildCommand, SetupBuildCommand.Trim());
        await _settings.SaveSettingAsync(BuildTestSettingsKeys.TestCommand, SetupTestCommand.Trim());
        await LoadChecksAsync();
        UpdateOutcome();
        if (HasChecks)
        {
            await RunChecksAsync();
        }
    }

    private void LoadSuggestions()
    {
        Suggestions.Clear();
        foreach (var suggestion in RunConfigurationDetector.DetectChecks(_coordinator.WorkingDirectoryPath))
        {
            Suggestions.Add(suggestion);
        }

        if (Suggestions.FirstOrDefault() is { } first && string.IsNullOrWhiteSpace(SetupBuildCommand) && string.IsNullOrWhiteSpace(SetupTestCommand))
        {
            SetupBuildCommand = first.BuildCommand;
            SetupTestCommand = first.TestCommand;
        }

        IsUnrecognized = Suggestions.Count == 0 && SetupIsEmpty;
        SetupHint = Suggestions.Count > 0
            ? $"This looks like a {Suggestions[0].Label} project, so we filled in its usual commands. Change them if you need to."
            : IsUnrecognized ? UnrecognizedText : "Type the commands that build and test your project. Leave one empty to skip it.";
    }

    partial void OnHasChecksChanged(bool value) => OnPropertyChanged(nameof(ShowSetup));

    private static string FirstLine(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        return line.Length > 120 ? line[..120] + "…" : line;
    }

    [RelayCommand]
    private void OpenSpec() => _coordinator.GoTo(FlowStep.Spec);

    partial void OnSpecNeedsReworkChanged(bool value) => UpdateOutcome();

    private void OnRunNumberMaybeChanged()
    {
        var hasRun = _checksRunForRun == _coordinator.RunNumber;
        if (hasRun != HasRunThisRun)
        {
            HasRunThisRun = hasRun;
            if (!hasRun)
            {
                foreach (var row in Checks)
                {
                    row.Reset();
                }

                ChecksSummary = HasChecks ? $"{Checks.Count} check(s) ready to run." : ChecksSummary;
            }

            UpdateOutcome();
        }
    }

    private void OnClaimsChanged()
    {
        if (Claims.IsResolved)
        {
            RefreshOpenItems();
            UpdateOutcome();
        }
        else
        {
            UpdatePrimary();
        }
    }

    private void RefreshOpenItems()
    {
        OpenItems.Clear();
        foreach (var task in _spec.GetOpenTasks())
        {
            OpenItems.Add(FlowPrompts.SummaryLine(task));
        }

        HasOpenItems = OpenItems.Count > 0;
        var done = _spec.GetDoneItemTitles().Count;
        OpenItemsText = _spec.OpenSpecPath is null
            ? "No spec is open, so there's nothing to verify against."
            : OpenItems.Count == 0
                ? $"Every item in {_spec.OpenSpecDisplayName} is done ({done})."
                : $"{OpenItems.Count} item(s) in {_spec.OpenSpecDisplayName} are still open ({done} done).";
    }

    private void UpdateOutcome()
    {
        Claims.ChecksFailed = Checks.Any(c => c.IsFailed);
        if (HasChecks && !HasRunThisRun)
        {
            Outcome = null;
            HasOutcome = false;
            OutcomeTitle = string.Empty;
            OutcomeReason = string.Empty;
            UpdatePrimary();
            return;
        }

        var recommendation = FlowOutcomeEvaluator.Evaluate(new OutcomeInputs(
            ChecksRun: HasChecks && HasRunThisRun,
            AnyCheckFailed: Checks.Any(c => c.IsFailed),
            OpenItemCount: _spec.GetOpenItemTitles().Count,
            SpecProblemFindingCount: SpecNeedsRework ? 1 : 0));

        Outcome = recommendation.Outcome;
        HasOutcome = true;
        OutcomeReason = recommendation.Reason;
        OutcomeTitle = recommendation.Outcome switch
        {
            FlowOutcome.ContinueToGit => "Ready to commit",
            FlowOutcome.NextRun => "Keep going: implement what's left",
            FlowOutcome.FixAndReimplement => "Fix and re-implement",
            _ => "Rework the spec",
        };
        UpdatePrimary();
    }

    private readonly IFlowUndoService? _undo;

    // specs/ease-of-use R3.2: take the last apply back out, then rebuild that task.
    [RelayCommand]
    private async Task UndoLastApplyAsync()
    {
        if (_undo is null || await _undo.UndoAsync() is not { } outcome)
        {
            return;
        }

        _coordinator.GoTo(FlowStep.Implement, FlowEntryReason.Back);
        FlowStatus = outcome.Message;
    }

    private void UpdatePrimary()
    {
        FlowPrimaryPulse = false;
        OtherOptions.Clear();
        if (IsRunning)
        {
            FlowPrimaryLabel = "Checking…";
            FlowPrimaryCommand = null;
            FlowPrimaryIsNavigationOnly = false;
            FlowPrimaryIsKeyboardSafe = false;
            FlowInstruction = "Checking that it works.";
            FlowHelp = ChecksSummary;
            FlowStatus = ChecksSummary;
            return;
        }

        if (!HasChecks)
        {
            var skip = SetupIsEmpty;
            FlowPrimaryLabel = skip ? "Skip checks →" : "Save and run checks";
            FlowPrimaryCommand = skip ? SkipChecksCommand : SaveChecksCommand;
            FlowPrimaryIsNavigationOnly = skip;
            FlowPrimaryIsKeyboardSafe = true;
            FlowInstruction = "How should we check your project?";
            FlowHelp = skip
                ? "Type the commands that build and test it, or skip checks and save your work."
                : "Tell Paarde how to build and test it. You only do this once per project.";
            FlowStatus = FlowHelp;
            if (!skip)
            {
                OtherOptions.Add(new FlowOption("Skip testing and save my work", "Commit without running any checks.", ContinueToGitCommand));
            }

            return;
        }

        if (Outcome is null)
        {
            FlowPrimaryLabel = "Run checks";
            FlowPrimaryCommand = RunChecksCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowPrimaryIsKeyboardSafe = true;
            FlowInstruction = "Check that it works.";
            FlowHelp = $"Runs {Checks.Count} check{(Checks.Count == 1 ? "" : "s")}: {string.Join(", ", Checks.Select(c => c.Name))}.";
            FlowStatus = ChecksSummary;
            return;
        }

        var failed = Checks.Count(c => c.IsFailed);

        // R6.4: the agent's completion claims are confirmed or dismissed before moving on.
        if (Claims.IsPending)
        {
            var confirmed = Claims.ConfirmedCount;
            FlowPrimaryLabel = confirmed > 0 ? Claims.MarkDoneLabel : "Leave them open";
            FlowPrimaryCommand = confirmed > 0 ? Claims.MarkDoneCommand : Claims.DismissCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowPrimaryIsKeyboardSafe = false;
            FlowInstruction = failed > 0
                ? $"{failed} check{(failed == 1 ? "" : "s")} failed. The agent says it finished {Claims.Claims.Count} task{(Claims.Claims.Count == 1 ? "" : "s")}."
                : $"The agent says it finished {Claims.Claims.Count} task{(Claims.Claims.Count == 1 ? "" : "s")}.";
            FlowHelp = failed > 0
                ? CompletionClaimsViewModel.ChecksFailedWarning
                : "Untick any that aren't really done, then mark the rest done in the task list.";
            FlowStatus = FlowHelp;
            if (confirmed > 0)
            {
                OtherOptions.Add(new FlowOption("Don't mark them", "Leave the task list as it is.", Claims.DismissCommand));
            }

            return;
        }

        FlowPrimaryIsNavigationOnly = true;
        FlowPrimaryIsKeyboardSafe = true;
        FlowPrimaryPulse = true;
        FlowStatus = OutcomeReason;
        var open = OpenItems.Count;
        switch (Outcome)
        {
            case FlowOutcome.ContinueToGit:
                FlowPrimaryLabel = "Save my work →";
                FlowPrimaryCommand = ContinueToGitCommand;
                FlowInstruction = HasChecks ? "Everything passed." : "Nothing left to build.";
                FlowHelp = "Save your work with a commit.";
                break;
            case FlowOutcome.NextRun:
                FlowPrimaryLabel = "Build the next task →";
                FlowPrimaryCommand = NextRunCommand;
                FlowInstruction = $"The checks passed. {open} task{(open == 1 ? " is" : "s are")} still open.";
                FlowHelp = "Build the next task, or save this one with a commit first (Other options).";
                break;
            case FlowOutcome.FixAndReimplement:
                FlowPrimaryLabel = "Fix it →";
                FlowPrimaryCommand = FixAndReimplementCommand;
                FlowInstruction = $"{failed} check{(failed == 1 ? "" : "s")} failed.";
                FlowHelp = "We'll send the failure back to the agent to fix. Open a check below to see what went wrong.";
                break;
            default:
                FlowPrimaryLabel = "Update the spec →";
                FlowPrimaryCommand = ReworkSpecCommand;
                FlowInstruction = "The spec may need changing.";
                FlowHelp = OutcomeReason;
                break;
        }

        if (Outcome != FlowOutcome.FixAndReimplement && failed > 0)
        {
            OtherOptions.Add(new FlowOption("Fix the failed checks", "Send the failures back to the agent.", FixAndReimplementCommand));
        }

        if (Outcome != FlowOutcome.NextRun && open > 0 && failed == 0)
        {
            OtherOptions.Add(new FlowOption("Build the next task", "Send the next open task to the agent.", NextRunCommand));
        }

        if (Outcome != FlowOutcome.ReworkSpec)
        {
            OtherOptions.Add(new FlowOption("The spec is wrong", "Go back and change the spec, then build again.", ReworkSpecCommand));
        }

        OtherOptions.Add(new FlowOption("Run the checks again", "Run every check again.", RunChecksCommand));
        if (Outcome == FlowOutcome.NextRun)
        {
            OtherOptions.Insert(0, new FlowOption("Save this task →", "Review and commit what's done so far, then build the next task.", ContinueToGitCommand));
        }
        else if (Outcome != FlowOutcome.ContinueToGit)
        {
            OtherOptions.Add(new FlowOption("Save my work anyway", "Commit even though it isn't finished.", ContinueToGitCommand));
        }

        if (_undo?.HasBatch == true)
        {
            OtherOptions.Add(new FlowOption("Undo the last apply", "Put the files back as they were and untick the task.", UndoLastApplyCommand));
        }
    }
}
