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
        ILogger<TestViewModel>? logger = null)
    {
        _logger = logger ?? NullLogger<TestViewModel>.Instance;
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
            ChecksSummary = "No checks are set up yet.";
            LoadSuggestions();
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
        var context = _spec.GetBuildContext();
        var tasks = _spec.GetOpenTasks();
        var prompt = failures.Count > 0
            ? FlowPrompts.Fix(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, failures, tasks)
            : FlowPrompts.Implement(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, tasks, context?.RequirementsText, context?.DesignText);
        var title = failures.Count > 0
            ? $"Fix {failures.Count} failed check{(failures.Count == 1 ? "" : "s")}"
            : "Build the remaining items";
        var items = failures.Count > 0
            ? failures.Select(f => $"{f.Name} failed: {FirstLine(f.Excerpt)}").ToList()
            : tasks.Select(FlowPrompts.SummaryLine).ToList();
        _promptLauncher.LoadLaunchRequest(new PromptLaunchRequest(prompt, _coordinator.WorkingDirectoryPath, AutoRun: false, title, items));
        Timeline.Insert(0, $"Round {_coordinator.RunNumber} · sent back to fix");
        _coordinator.StartNextRun(FlowEntryReason.Fix, failures.Count > 0
            ? $"fixing {failures.Count} failed check{(failures.Count == 1 ? "" : "s")}"
            : "building the remaining items");
    }

    [RelayCommand]
    private void NextRun()
    {
        var context = _spec.GetBuildContext();
        var open = _spec.GetOpenTasks();
        var prompt = FlowPrompts.Implement(_spec.OpenSpecPath, _coordinator.WorkingDirectoryPath, open, context?.RequirementsText, context?.DesignText);
        var title = $"Build the {open.Count} remaining item{(open.Count == 1 ? "" : "s")}";
        _promptLauncher.LoadLaunchRequest(new PromptLaunchRequest(prompt, _coordinator.WorkingDirectoryPath, AutoRun: false, title, open.Select(FlowPrompts.SummaryLine).ToList()));
        Timeline.Insert(0, $"Round {_coordinator.RunNumber} · continuing with the open items");
        _coordinator.StartNextRun(FlowEntryReason.Next, $"building the {open.Count} remaining item{(open.Count == 1 ? "" : "s")}");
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
        foreach (var suggestion in SuggestedChecks.Detect(_coordinator.WorkingDirectoryPath))
        {
            Suggestions.Add(suggestion);
        }

        if (Suggestions.FirstOrDefault() is { } first && string.IsNullOrWhiteSpace(SetupBuildCommand) && string.IsNullOrWhiteSpace(SetupTestCommand))
        {
            SetupBuildCommand = first.BuildCommand;
            SetupTestCommand = first.TestCommand;
        }

        SetupHint = Suggestions.Count > 0
            ? $"This looks like a {Suggestions[0].Label} project, so we filled in its usual commands. Change them if you need to."
            : "Type the commands that build and test your project. Leave one empty to skip it.";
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

    private void UpdatePrimary()
    {
        FlowPrimaryPulse = false;
        OtherOptions.Clear();
        if (IsRunning)
        {
            FlowPrimaryLabel = "Checking…";
            FlowPrimaryCommand = null;
            FlowPrimaryIsNavigationOnly = false;
            FlowInstruction = "Checking that it works.";
            FlowHelp = ChecksSummary;
            FlowStatus = ChecksSummary;
            return;
        }

        if (!HasChecks)
        {
            FlowPrimaryLabel = "Save and run checks";
            FlowPrimaryCommand = SaveChecksCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowInstruction = "How should we check your project?";
            FlowHelp = "Tell Paarde how to build and test it. You only do this once per project.";
            FlowStatus = FlowHelp;
            OtherOptions.Add(new FlowOption("Skip testing and save my work", "Commit without running any checks.", ContinueToGitCommand));
            return;
        }

        if (Outcome is null)
        {
            FlowPrimaryLabel = "Run checks";
            FlowPrimaryCommand = RunChecksCommand;
            FlowPrimaryIsNavigationOnly = false;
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
                FlowPrimaryLabel = "Build what's left →";
                FlowPrimaryCommand = NextRunCommand;
                FlowInstruction = $"The checks passed, but {open} item{(open == 1 ? " is" : "s are")} still open.";
                FlowHelp = "Send the open items back to the agent, or save what you have.";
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
            OtherOptions.Add(new FlowOption("Build what's left", "Send the open spec items back to the agent.", NextRunCommand));
        }

        if (Outcome != FlowOutcome.ReworkSpec)
        {
            OtherOptions.Add(new FlowOption("The spec is wrong", "Go back and change the spec, then build again.", ReworkSpecCommand));
        }

        OtherOptions.Add(new FlowOption("Run the checks again", "Run every check again.", RunChecksCommand));
        if (Outcome != FlowOutcome.ContinueToGit)
        {
            OtherOptions.Add(new FlowOption("Save my work anyway", "Commit even though it isn't finished.", ContinueToGitCommand));
        }
    }
}

// One choice under the Test step's "Other options".
public sealed record FlowOption(string Label, string Description, ICommand Command);

// Build/test commands Paarde suggests for a project it recognizes.
public sealed record SuggestedChecks(string Label, string BuildCommand, string TestCommand)
{
    public string Display => string.Join("  ·  ", new[] { BuildCommand, TestCommand }.Where(c => c.Length > 0));

    public static IReadOnlyList<SuggestedChecks> Detect(string? folder)
    {
        var found = new List<SuggestedChecks>();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return found;
        }

        bool Has(string pattern) => Directory.EnumerateFiles(folder, pattern, SearchOption.TopDirectoryOnly).Any();
        bool HasDeep(string pattern)
        {
            try
            {
                return Directory.EnumerateFiles(folder, pattern, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Any();
            }
            catch (IOException)
            {
                return false;
            }
        }

        if (Has("*.sln") || Has("*.slnx") || HasDeep("*.csproj"))
        {
            found.Add(new SuggestedChecks(".NET", "dotnet build", "dotnet test"));
        }

        if (Has("package.json"))
        {
            found.Add(new SuggestedChecks("Node", "npm run build --if-present", "npm test"));
        }

        if (Has("Cargo.toml"))
        {
            found.Add(new SuggestedChecks("Rust", "cargo build", "cargo test"));
        }

        if (Has("go.mod"))
        {
            found.Add(new SuggestedChecks("Go", "go build ./...", "go test ./..."));
        }

        if (Has("pyproject.toml") || Has("setup.py") || Has("requirements.txt"))
        {
            found.Add(new SuggestedChecks("Python", string.Empty, "pytest"));
        }

        if (Has("pom.xml"))
        {
            found.Add(new SuggestedChecks("Maven", "mvn -q compile", "mvn -q test"));
        }

        if (Has("build.gradle") || Has("build.gradle.kts"))
        {
            found.Add(new SuggestedChecks("Gradle", "./gradlew build -x test", "./gradlew test"));
        }

        return found;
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
