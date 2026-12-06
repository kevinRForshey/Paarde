using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels;

// Epic 35 R5: the Test step. Runs the configured checks in order, shows what's still open in the
// spec, and recommends one way forward: fix & re-implement, another run, rework the spec, or
// continue to Git. The recommendation is also the footer's primary button.
public sealed partial class TestViewModel : ObservableObject, IFlowStepPage, INavigationAware
{
    private readonly IFlowCoordinator _coordinator;
    private readonly IBuildTestRunner _runner;
    private readonly ILocalSettingsService _settings;
    private readonly IFlowSpecSource _spec;
    private readonly IPromptLauncher _promptLauncher;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private CancellationTokenSource? _runCancellation;
    private int _checksRunForRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunChecksCommand), nameof(CancelChecksCommand))]
    private bool isRunning;

    [ObservableProperty]
    private bool hasChecks;

    [ObservableProperty]
    private bool hasRunThisRun;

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

    [ObservableProperty]
    private string? flowStatus;

    public ObservableCollection<CheckRowViewModel> Checks { get; } = new();

    public ObservableCollection<string> OpenItems { get; } = new();

    public ObservableCollection<string> Timeline { get; } = new();

    public FlowStep FlowStep => FlowStep.Test;

    public TestViewModel(
        IFlowCoordinator coordinator,
        IBuildTestRunner runner,
        ILocalSettingsService settings,
        IFlowSpecSource spec,
        IPromptLauncher promptLauncher,
        IDialogService dialogService,
        INavigationService navigationService)
    {
        _coordinator = coordinator;
        _runner = runner;
        _settings = settings;
        _spec = spec;
        _promptLauncher = promptLauncher;
        _dialogService = dialogService;
        _navigationService = navigationService;
        coordinator.StateChanged += (_, _) => OnRunNumberMaybeChanged();
        UpdateOutcome();
    }

    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            await ArriveAsync(_coordinator.EntryReasonFor(typeof(TestViewModel).FullName!));
        }
        catch (Exception ex)
        {
            ChecksSummary = $"Couldn't load the checks: {ex.Message}";
        }
    }

    public void OnNavigatedFrom()
    {
    }

    // Loads the checks and spec state, then (Settings ▸ Flow ▸ Run checks on arrival) runs the checks
    // when arriving from an apply or Next and they haven't run for this run yet.
    public async Task ArriveAsync(FlowEntryReason? reason = null)
    {
        reason ??= _coordinator.EntryReasonFor(typeof(TestViewModel).FullName!);
        if (IsRunning)
        {
            return;
        }

        await LoadChecksAsync();
        RefreshOpenItems();
        UpdateOutcome();

        var runOnArrival = await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.RunChecksOnArrival) ?? true;
        if (runOnArrival && HasChecks && _checksRunForRun != _coordinator.RunNumber
            && reason is FlowEntryReason.AfterApply or FlowEntryReason.Next)
        {
            await RunChecksAsync();
        }
    }

    public async Task LoadChecksAsync()
    {
        var checks = new List<FlowCheck>();
        var build = await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.BuildCommand);
        if (!string.IsNullOrWhiteSpace(build))
        {
            checks.Add(new FlowCheck("Build", build.Trim()));
        }

        var test = await _settings.ReadSettingAsync<string>(BuildTestSettingsKeys.TestCommand);
        if (!string.IsNullOrWhiteSpace(test))
        {
            checks.Add(new FlowCheck("Tests", test.Trim()));
        }

        checks.AddRange(ParseAdditionalChecks(await _settings.ReadSettingAsync<string>(FlowSettingsKeys.AdditionalChecks)));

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
            ChecksSummary = "No checks are configured. Add a build and test command in Settings.";
        }
        else if (!HasRunThisRun)
        {
            ChecksSummary = $"{Checks.Count} check(s) ready to run.";
        }
    }

    // "Name: command" or just "command", one per line; blank lines and # comments are skipped.
    public static IReadOnlyList<FlowCheck> ParseAdditionalChecks(string? text)
    {
        var checks = new List<FlowCheck>();
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf(": ", StringComparison.Ordinal);
            checks.Add(separator > 0 && separator <= 40
                ? new FlowCheck(line[..separator].Trim(), line[(separator + 2)..].Trim())
                : new FlowCheck(line, line));
        }

        return checks;
    }

    [RelayCommand(CanExecute = nameof(CanRunChecks))]
    private async Task RunChecksAsync()
    {
        if (string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath) || Checks.Count == 0)
        {
            return;
        }

        var timeoutSeconds = await _settings.ReadSettingAsync<int?>(FlowSettingsKeys.CheckTimeoutSeconds) ?? FlowSettingsKeys.DefaultCheckTimeoutSeconds;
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
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds)));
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
                catch (Exception ex)
                {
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
        var prompt = failures.Count > 0
            ? FlowPrompts.Fix(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, failures, _spec.GetOpenItemTitles())
            : FlowPrompts.Implement(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, _spec.GetOpenItemTitles());
        _promptLauncher.LoadLaunchRequest(new PromptLaunchRequest(prompt, _coordinator.WorkingDirectoryPath, AutoRun: false));
        Timeline.Insert(0, $"Run {_coordinator.RunNumber} · sent back to fix");
        _coordinator.StartNextRun(FlowEntryReason.Fix);
    }

    [RelayCommand]
    private void NextRun()
    {
        var prompt = FlowPrompts.Implement(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, _spec.GetOpenItemTitles());
        _promptLauncher.LoadLaunchRequest(new PromptLaunchRequest(prompt, _coordinator.WorkingDirectoryPath, AutoRun: false));
        Timeline.Insert(0, $"Run {_coordinator.RunNumber} · continuing with the open items");
        _coordinator.StartNextRun(FlowEntryReason.Next);
    }

    [RelayCommand]
    private void ReworkSpec()
    {
        Timeline.Insert(0, $"Run {_coordinator.RunNumber} · back to the spec for rework");
        SpecNeedsRework = false;
        _coordinator.ReworkSpec();
    }

    [RelayCommand]
    private async Task ContinueToGitAsync()
    {
        if (Outcome != FlowOutcome.ContinueToGit)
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

    private void RefreshOpenItems()
    {
        OpenItems.Clear();
        foreach (var title in _spec.GetOpenItemTitles())
        {
            OpenItems.Add(title);
        }

        HasOpenItems = OpenItems.Count > 0;
        var done = _spec.GetDoneItemTitles().Count;
        OpenItemsText = _spec.OpenSpecPath is null
            ? "No spec is open, so there's nothing to verify against."
            : OpenItems.Count == 0
                ? $"Every item in {_spec.OpenSpecDisplayName} is done ({done})."
                : $"{OpenItems.Count} item(s) in {_spec.OpenSpecDisplayName} are still open ({done} done). Tick them off on the Spec step as they're finished.";
    }

    private void UpdateOutcome()
    {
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

    private void UpdatePrimary()
    {
        if (IsRunning)
        {
            FlowPrimaryLabel = "Running checks…";
            FlowPrimaryCommand = null;
            FlowPrimaryIsNavigationOnly = false;
            return;
        }

        if (Outcome is null)
        {
            FlowPrimaryLabel = "Run checks";
            FlowPrimaryCommand = RunChecksCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowStatus = ChecksSummary;
            return;
        }

        FlowPrimaryIsNavigationOnly = true;
        FlowStatus = OutcomeReason;
        (FlowPrimaryLabel, FlowPrimaryCommand) = Outcome switch
        {
            FlowOutcome.ContinueToGit => ("Next: Commit in Git →", (ICommand)ContinueToGitCommand),
            FlowOutcome.NextRun => ($"Next: Start run {_coordinator.RunNumber + 1} →", NextRunCommand),
            FlowOutcome.FixAndReimplement => ("Next: Fix & re-implement →", FixAndReimplementCommand),
            _ => ("Next: Rework the spec →", ReworkSpecCommand),
        };
    }
}

public sealed partial class CheckRowViewModel(FlowCheck check) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(Glyph), nameof(IsFailed), nameof(IsPassed), nameof(IsActive))]
    private CheckState state = CheckState.Pending;

    [ObservableProperty]
    private string durationText = string.Empty;

    [ObservableProperty]
    private string output = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExcerpt))]
    private string excerpt = string.Empty;

    [ObservableProperty]
    private bool isExpanded;

    public FlowCheck Check { get; } = check;

    public string Name => Check.Name;

    public string Command => Check.Command;

    public bool IsFailed => State is CheckState.Failed or CheckState.TimedOut or CheckState.Cancelled;

    public bool IsPassed => State == CheckState.Passed;

    public bool IsActive => State == CheckState.Running;

    public bool HasExcerpt => Excerpt.Length > 0;

    public string Glyph => State switch
    {
        CheckState.Passed => "✓",
        CheckState.Failed or CheckState.TimedOut => "✗",
        CheckState.Cancelled => "⊘",
        CheckState.Running => "…",
        CheckState.Skipped => "–",
        _ => "○",
    };

    public string StateText => State switch
    {
        CheckState.TimedOut => "Timed out",
        _ => State.ToString(),
    };

    public void Reset()
    {
        State = CheckState.Pending;
        DurationText = string.Empty;
        Output = string.Empty;
        Excerpt = string.Empty;
        IsExpanded = false;
    }

    public void SetState(CheckState newState) => State = newState;

    public void SetResult(CommandResult result)
    {
        Output = string.Join('\n', new[] { result.StandardOutput, result.StandardError }.Where(s => !string.IsNullOrEmpty(s)));
        DurationText = result.Duration.TotalSeconds < 1 ? "<1s" : $"{result.Duration.TotalSeconds:F1}s";
        State = result.Succeeded ? CheckState.Passed : CheckState.Failed;
        Excerpt = result.Succeeded ? string.Empty : FailureExcerpt.Build(result.StandardOutput, result.StandardError);
        if (Excerpt.Length == 0 && !result.Succeeded)
        {
            Excerpt = $"Exited with code {result.ExitCode} and no output.";
        }

        IsExpanded = !result.Succeeded;
    }
}
