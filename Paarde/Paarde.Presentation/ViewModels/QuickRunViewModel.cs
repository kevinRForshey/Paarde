using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Models;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Planning;

namespace Paarde.Presentation.ViewModels;

public enum QuickRunStage
{
    Idle,
    Planning,
    Building,
    Testing,
    Fixing,
    Committing,
    Pushing,
    Done,
    Failed,
    Cancelled,

    // R7.2, R7.3: the work was too big for a quick run and went to the spec-driven flow.
    HandedOff,
}

// One line of the Quick run's progress list ("✓ Built #2: Add the parser (3 files)").
public sealed record QuickRunLogEntry(string Glyph, string Text);

// specs/quick-run R7.2, R7.3: a prompt the quick run passed to the spec-driven flow. TasksPath is the
// unapproved plan it wrote (R7.3), or null when the prompt itself was too long to plan (R7.2).
public sealed record QuickRunHandoff(string Prompt, string? TasksPath, string Reason);

// specs/quick-run: one prompt in, committed and pushed code out. The agent plans a short task list
// (a quick spec), builds it one task per run exactly like the Build step, then the configured
// checks run; failures go back to the agent up to MaxFixAttempts times. When everything passes,
// the changed files are committed and pushed, and the flow moves to the Git step to show it.
// It drives the same services the pages use (not their commands) so no confirm dialog stops it.
public sealed partial class QuickRunViewModel : ObservableObject
{
    // R4.3: how many times failing checks go back to the agent before the run stops.
    public const int MaxFixAttempts = 3;

    // R7.3: a plan with more open tasks than this is reviewed on the Spec step instead of built.
    public const int MaxQuickTasks = 6;

    private readonly IFlowCoordinator _coordinator;
    private readonly IQuickRunAgent _agent;
    private readonly IApplyOrchestrationService _apply;
    private readonly IBuildTestRunner _checks;
    private readonly IGitService _git;
    private readonly ILocalSettingsService _settings;
    private readonly IReviewPolicyProvider? _reviewPolicy;
    private readonly IAgentGate? _agentGate;
    private readonly ILogger<QuickRunViewModel> _logger;
    private CancellationTokenSource? _cancellation;

    // R7.1: the box the user types into. Starting a run moves its text to RunPrompt, so the box is
    // empty (and editable) while the run goes on.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    private string prompt = string.Empty;

    // The prompt the current or last run is working on ("Working on" on the card).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRunPrompt))]
    private string? runPrompt;

    // R5.4: commit always happens when the checks pass; pushing can be turned off.
    [ObservableProperty]
    private bool pushWhenDone = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(IsFinished), nameof(CanChangeOptions))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(CancelCommand))]
    private QuickRunStage stage;

    // What's happening right now, in one line.
    [ObservableProperty]
    private string statusText = string.Empty;

    // Why the run stopped, when it failed.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? errorText;

    // Whether the Spec step shows the card (in place of its picker and workspace). Closing it
    // doesn't stop a run; reopening shows it.
    [ObservableProperty]
    private bool isOpen;

    // The quick spec this run planned (specs/<name>/tasks.md), once it exists.
    [ObservableProperty]
    private string? tasksPath;

    private readonly IFlowUndoService? _undo;

    public QuickRunViewModel(
        IFlowCoordinator coordinator,
        IQuickRunAgent agent,
        IApplyOrchestrationService apply,
        IBuildTestRunner checks,
        IGitService git,
        ILocalSettingsService settings,
        IReviewPolicyProvider? reviewPolicy = null,
        ILogger<QuickRunViewModel>? logger = null,
        IFlowUndoService? undo = null,
        IAgentGate? agentGate = null)
    {
        _undo = undo;
        _coordinator = coordinator;
        _agent = agent;
        _apply = apply;
        _checks = checks;
        _git = git;
        _settings = settings;
        _reviewPolicy = reviewPolicy;
        _logger = logger ?? NullLogger<QuickRunViewModel>.Instance;
        coordinator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath))
            {
                OnPropertyChanged(nameof(BlockedReason));
                StartCommand.NotifyCanExecuteChanged();
            }
        };
        _agentGate = agentGate;
        if (agentGate is not null)
        {
            agentGate.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(BlockedReason));
                StartCommand.NotifyCanExecuteChanged();
            };
        }

        if (reviewPolicy is not null)
        {
            reviewPolicy.PolicyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(BlockedReason));
                StartCommand.NotifyCanExecuteChanged();
            };
        }
    }

    public ObservableCollection<QuickRunLogEntry> Log { get; } = [];

    // The live agent run, for elapsed time and streamed text on the card.
    public PromptViewModel? Agent => _agent.Prompt;

    public bool IsRunning => Stage is QuickRunStage.Planning or QuickRunStage.Building or QuickRunStage.Testing
        or QuickRunStage.Fixing or QuickRunStage.Committing or QuickRunStage.Pushing;

    public bool IsFinished => Stage is QuickRunStage.Done or QuickRunStage.Failed or QuickRunStage.Cancelled or QuickRunStage.HandedOff;

    public bool HasRunPrompt => !string.IsNullOrEmpty(RunPrompt);

    // Options such as "Push when the checks pass" are read when the run starts, so they lock while it
    // runs. The prompt box doesn't (R7.1).
    public bool CanChangeOptions => !IsRunning;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    // R1.5: Quick run applies changes without a manual review, so it's off while review is enforced.
    public string? BlockedReason =>
        string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath) ? "Choose a project folder first."
        : _agentGate?.Reason is { } agent ? agent
        : _reviewPolicy?.Effective.IsEnforced == true ? "Code review is enforced for this project, so changes can't be applied without your review. Use New spec instead."
        : null;

    // The flow footer while the card is open (the Spec step shows these).
    public string FooterLabel => IsRunning ? "Stop" : "Plan, build, test and push →";

    public System.Windows.Input.ICommand FooterCommand => IsRunning ? CancelCommand : StartCommand;

    public string FooterInstruction => Stage switch
    {
        _ when IsRunning => StatusText,
        QuickRunStage.Done => StatusText,
        QuickRunStage.Failed => "The quick run stopped.",
        QuickRunStage.Cancelled => "The quick run was stopped.",
        QuickRunStage.HandedOff => StatusText,
        _ => "Say what you want changed.",
    };

    public string FooterHelp => IsRunning
        ? "Planning, building, testing and committing run one after another. Stop ends the run after the current step."
        : BlockedReason ?? "The agent plans a short task list, builds each task, runs your checks and fixes failures, then commits and pushes.";

    // Raised when a run ends, however it ended, so the Spec step can refresh its spec list.
    public event EventHandler? Finished;

    // R7.2, R7.3: raised instead of Finished when the work goes to the spec-driven flow; the Spec
    // step opens the new spec.
    public event EventHandler<QuickRunHandoff>? HandedOff;

    // The whole run, for tests to await.
    internal Task Completion { get; private set; } = Task.CompletedTask;

    private bool CanStart() => !IsRunning && !string.IsNullOrWhiteSpace(Prompt) && BlockedReason is null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync()
    {
        var text = Prompt.Trim();
        RunPrompt = text;
        Prompt = string.Empty;
        Log.Clear();
        ErrorText = null;
        TasksPath = null;

        // R7.2: the same limit the planning suggestion uses for a task list; longer prompts get a
        // full spec instead of an unattended run.
        if (PlanningSuggester.Suggest(text, justDoItAvailable: false) == PlanningLevel.FullSpec)
        {
            HandOff(new QuickRunHandoff(text, null,
                $"That's more than {PlanningSuggester.TaskListMaxWords} words, so it's planned as a full spec: the agent is drafting its requirements for you to review."));
            return Task.CompletedTask;
        }

        Completion = RunAsync(text);
        return Completion;
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel() => _cancellation?.Cancel();

    [RelayCommand]
    private void Open() => IsOpen = true;

    [RelayCommand]
    private void Close() => IsOpen = false;

    // Clears a finished run so the card shows an empty prompt again.
    [RelayCommand]
    private void Reset()
    {
        if (IsRunning)
        {
            return;
        }

        Prompt = string.Empty;
        RunPrompt = null;
        Log.Clear();
        ErrorText = null;
        StatusText = string.Empty;
        TasksPath = null;
        Stage = QuickRunStage.Idle;
    }

    private async Task RunAsync(string text)
    {
        var folder = _coordinator.WorkingDirectoryPath;
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        var applied = new HashSet<string>(StringComparer.Ordinal);
        var built = new List<string>();
        QuickRunHandoff? handoff = null;

        try
        {
            var tasksPath = await PlanAsync(folder, text, token);
            TasksPath = tasksPath;
            await BuildAllAsync(folder, tasksPath, applied, built, token);
            await TestAndFixAsync(folder, tasksPath, applied, token);
            await CommitAndPushAsync(folder, tasksPath, applied, built, token);
            Stage = QuickRunStage.Done;
        }
        catch (OperationCanceledException)
        {
            Stage = QuickRunStage.Cancelled;
            StatusText = "Stopped.";
            Add("■", applied.Count == 0
                ? "Stopped. No files were changed."
                : $"Stopped. {applied.Count} file(s) were already changed; they're on the Save step if you want to keep or undo them.");
        }
        catch (QuickRunHandoffException ex)
        {
            handoff = ex.Handoff;
        }
        catch (QuickRunException ex)
        {
            Fail(ex.Message);
        }
        // Boundary: the run drives the agent, the file system, the user's own check commands and git.
        // Anything unexpected is logged and shown on the card rather than lost.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Quick run failed.");
            Fail($"Something went wrong: {ex.Message}");
        }
        finally
        {
            _cancellation.Dispose();
            _cancellation = null;
            if (handoff is null)
            {
                Finished?.Invoke(this, EventArgs.Empty);
            }
        }

        if (handoff is not null)
        {
            HandOff(handoff);
        }
    }

    // R2: the agent writes specs/<name>/tasks.md; it's saved as an approved quick spec. R7.3: a plan
    // over MaxQuickTasks is saved unapproved and handed to the Spec step instead.
    private async Task<string> PlanAsync(string folder, string text, CancellationToken token)
    {
        Begin(QuickRunStage.Planning, "Planning the work…");
        var target = SpecScaffold.NewSpecPath(folder, text);
        var relative = Path.GetRelativePath(folder, target).Replace('\\', '/');
        var result = await RunAgentAsync(SpecPrompts.QuickRunTasks(text, relative, MaxQuickTasks), folder, RunKind.SpecDraft, "Plan the work", token);
        var plan = SpecDraftRunner.PickDraft(result.Files, folder, target)
            ?? throw new QuickRunException("The agent didn't write a plan. Try rewording the prompt.");

        var tasks = QuickSpec.OpenTasksIn(plan);
        if (tasks.Count == 0)
        {
            QuickSpec.Save(target, plan);
            throw new QuickRunException($"The plan in {relative} has no tasks to build.");
        }

        if (tasks.Count > MaxQuickTasks)
        {
            QuickSpec.Save(target, plan, approved: false);
            throw new QuickRunHandoffException(new QuickRunHandoff(text, target,
                $"The plan has {tasks.Count} tasks, more than a quick run builds unattended ({MaxQuickTasks}). Review the plan in {relative}, approve it, then build it step by step."));
        }

        QuickSpec.Save(target, plan);

        Add("✓", $"Planned {tasks.Count} task(s) in {relative}.");
        return target;
    }

    // R3: one task per agent run, applied and ticked before the next, like the Build step.
    private async Task BuildAllAsync(string folder, string tasksPath, HashSet<string> applied, List<string> built, CancellationToken token)
    {
        var total = QuickSpec.OpenTasks(tasksPath).Count;
        for (var round = 1; QuickSpec.OpenTasks(tasksPath) is { Count: > 0 } open; round++)
        {
            var task = open[0];
            var line = FlowPrompts.SummaryLine(task);
            Begin(QuickRunStage.Building, $"Building task {Math.Min(round, total)} of {total}: {line}");
            var prompt = FlowPrompts.Implement(tasksPath, folder, open);
            var result = await RunAgentAsync(prompt, folder, RunKind.Build, FlowPrompts.TaskTitle(task), token);
            var count = Apply(result.Files, folder, applied, $"task {task.Id}", out var batch);

            // R3.4: a task is ticked even when the agent changed nothing (it judged the task already
            // done); if it can't be ticked the loop would build it forever, so the run stops.
            if (!QuickSpec.MarkDone(tasksPath, task.Id))
            {
                throw new QuickRunException($"Couldn't tick {task.Id} in the task list, so the run stopped to avoid building it again.");
            }

            // specs/ease-of-use T7 (R3.1, R3.4): each task's apply is the batch Undo takes back,
            // with its tick. A task that changed nothing leaves the previous batch in place.
            if (batch.Count > 0)
            {
                _undo?.Record(batch, tasksPath);
                _undo?.AddTickedTasks([task.Id]);
            }

            built.Add(line);
            Add("✓", count == 0 ? $"{line}: no file changes needed." : $"Built {line} ({count} file(s)).");
        }
    }

    // R4: the configured checks; failures go back to the agent up to MaxFixAttempts times.
    private async Task TestAndFixAsync(string folder, string tasksPath, HashSet<string> applied, CancellationToken token)
    {
        var checks = await LoadChecksAsync(folder);
        if (checks.Count == 0)
        {
            Add("!", "No build or test checks are set up, so nothing was tested. Set them up on the Test step.");
            return;
        }

        var timeout = await FlowCheckSettings.TimeoutAsync(_settings);
        for (var attempt = 0; ; attempt++)
        {
            Begin(QuickRunStage.Testing, attempt == 0 ? "Running the checks…" : $"Running the checks again (fix {attempt} of {MaxFixAttempts})…");
            var failures = await RunChecksAsync(checks, folder, timeout, token);
            if (failures.Count == 0)
            {
                Add("✓", $"All {checks.Count} check(s) passed.");
                return;
            }

            var names = string.Join(", ", failures.Select(f => f.Name));
            if (attempt == MaxFixAttempts)
            {
                throw new QuickRunException($"{names} still failing after {MaxFixAttempts} fixes. Nothing was committed. Open the Test step to see the output.");
            }

            Add("✗", $"{names} failed. Asking the agent to fix it ({attempt + 1} of {MaxFixAttempts}).");
            Begin(QuickRunStage.Fixing, $"Fixing {names}…");
            var prompt = FlowPrompts.Fix(tasksPath, folder, failures, []);
            var result = await RunAgentAsync(prompt, folder, RunKind.Build, $"Fix {names}", token);
            var count = Apply(result.Files, folder, applied, "the fix", out var batch);
            if (batch.Count > 0)
            {
                _undo?.Record(batch, tasksPath);
            }

            Add(count == 0 ? "!" : "✓", count == 0 ? "The agent didn't change any files for the fix." : $"Applied the fix ({count} file(s)).");
        }
    }

    // The checks from Settings; with none, the ones the Test step would suggest for this project.
    private async Task<IReadOnlyList<FlowCheck>> LoadChecksAsync(string folder)
    {
        var checks = await FlowCheckSettings.LoadAsync(_settings);
        if (checks.Count > 0 || RunConfigurationDetector.DetectChecks(folder).FirstOrDefault() is not { } suggested)
        {
            return checks;
        }

        Add("•", $"No checks are set up; using the {suggested.Label} defaults: {suggested.Display}.");
        return new[] { new FlowCheck("Build", suggested.BuildCommand), new FlowCheck("Tests", suggested.TestCommand) }
            .Where(c => !string.IsNullOrWhiteSpace(c.Command))
            .ToList();
    }

    // Stops at the first failure, like the Test step's default (the later checks depend on the build).
    private async Task<IReadOnlyList<(string Name, string Excerpt)>> RunChecksAsync(IReadOnlyList<FlowCheck> checks, string folder, TimeSpan timeout, CancellationToken token)
    {
        foreach (var check in checks)
        {
            StatusText = $"Running {check.Name}: {check.Command}";
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(timeout);
            try
            {
                var result = await _checks.RunAsync(check.Command, folder, limit.Token);
                if (!result.Succeeded)
                {
                    var excerpt = FailureExcerpt.Build(result.StandardOutput, result.StandardError);
                    return [(check.Name, excerpt.Length == 0 ? $"Exited with code {result.ExitCode} and no output." : excerpt)];
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return [(check.Name, $"Timed out after {(int)timeout.TotalSeconds} second(s).")];
            }
        }

        return [];
    }

    // R5: stage what this run changed plus its spec, commit, push, then show the Git step.
    private async Task CommitAndPushAsync(string folder, string tasksPath, HashSet<string> applied, List<string> built, CancellationToken token)
    {
        Begin(QuickRunStage.Committing, "Committing…");
        var state = await _git.GetStateAsync(folder, token);
        if (!state.IsRepository)
        {
            Add("!", "The project isn't a git repository, so nothing was committed.");
            Finish("Done. Changes are on disk but not committed.");
            return;
        }

        var specFolder = Path.GetDirectoryName(tasksPath)!;
        var paths = applied
            .Append(Path.GetRelativePath(folder, tasksPath))
            .Append(Path.GetRelativePath(folder, SpecStatusFile.PathIn(specFolder)))
            .Select(p => p.Replace('\\', '/'))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Check(await _git.StageAsync(folder, paths, token), "Couldn't stage the changed files");

        var name = Path.GetFileName(specFolder);
        var message = CommitMessageTemplate.Build(name, built, _coordinator.RunNumber);
        Check(await _git.CommitAsync(folder, message.TrimEnd() + "\n", token), "Couldn't commit");
        _undo?.Clear();
        Add("✓", $"Committed {paths.Count} file(s) on {state.BranchName ?? "the current branch"}.");

        if (!PushWhenDone)
        {
            Finish("Done. Committed; not pushed.");
            return;
        }

        if (state.IsDetached || string.IsNullOrEmpty(state.BranchName))
        {
            Add("!", "Not on a branch, so the commit wasn't pushed.");
            Finish("Done. Committed; not pushed.");
            return;
        }

        Begin(QuickRunStage.Pushing, $"Pushing {state.BranchName}…");
        Check(await _git.PushAsync(folder, state.BranchName, state.Upstream is not null, token), "The commit is saved, but pushing failed");
        Add("✓", $"Pushed {state.BranchName}{(state.Upstream is null ? " to origin" : string.Empty)}.");
        Finish("Done. Committed and pushed.");
    }

    // Applies every proposed change with no dialogs: protected paths are skipped, as declining the
    // Build step's protected-path prompt would. Returns how many files were written.
    private int Apply(IReadOnlyList<ProposedFileChangeViewModel> files, string folder, HashSet<string> applied, string what, out IReadOnlyList<string> batch)
    {
        batch = [];
        if (files.Count == 0)
        {
            return 0;
        }

        var result = _apply.ApplySelected(files, folder, allowProtectedPaths: false, stageAppliedFiles: false);
        batch = result.Results.Where(r => r.Outcome == FileApplyOutcome.Applied).Select(r => r.FilePath).ToList();
        foreach (var file in batch)
        {
            applied.Add(file);
        }

        if (result.ProtectedPathBlockedCount > 0)
        {
            Add("!", $"Skipped protected file(s) for {what}: {string.Join(", ", result.ProtectedPathBlockedFiles.Select(r => r.FilePath))}.");
        }

        var problems = result.Results
            .Where(r => r.Outcome is FileApplyOutcome.Failed or FileApplyOutcome.Conflict)
            .Select(r => r.Outcome == FileApplyOutcome.Conflict ? $"{r.FilePath} (changed on disk)" : $"{r.FilePath} ({r.ErrorMessage})")
            .ToList();
        if (problems.Count > 0)
        {
            throw new QuickRunException($"Couldn't apply {what}: {string.Join("; ", problems)}.");
        }

        return result.AppliedCount;
    }

    private async Task<QuickAgentResult> RunAgentAsync(string promptText, string folder, RunKind kind, string title, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = await _agent.RunAsync(promptText, folder, kind, title, token);
        if (result.Cancelled || token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }

        return result.Error is { } error ? throw new QuickRunException(error) : result;
    }

    private static void Check(GitResult result, string what)
    {
        if (!result.Succeeded)
        {
            throw new QuickRunException($"{what}: {result.Message}");
        }
    }

    private void Begin(QuickRunStage next, string status)
    {
        Stage = next;
        StatusText = status;
    }

    private void Finish(string status)
    {
        StatusText = status;
        foreach (var step in new[] { FlowStep.Spec, FlowStep.Implement, FlowStep.Test })
        {
            _coordinator.CompleteStep(step);
        }

        _coordinator.GoTo(FlowStep.Git, FlowEntryReason.Next);
    }

    private void Fail(string message)
    {
        Stage = QuickRunStage.Failed;
        ErrorText = message;
        StatusText = "Stopped.";
        Add("✗", message);
    }

    private void Add(string glyph, string text) => Log.Add(new QuickRunLogEntry(glyph, text));

    // R7.4: says why on the card's log, then lets the Spec step take over.
    private void HandOff(QuickRunHandoff handoff)
    {
        Add("→", handoff.Reason);
        Stage = QuickRunStage.HandedOff;
        StatusText = handoff.TasksPath is null ? "Moved to a full spec." : "Moved to the spec flow for review.";
        HandedOff?.Invoke(this, handoff);
    }

    partial void OnStageChanged(QuickRunStage value) => OnPropertyChanged(nameof(BlockedReason));

    private sealed class QuickRunException(string message) : Exception(message);

    private sealed class QuickRunHandoffException(QuickRunHandoff handoff) : Exception(handoff.Reason)
    {
        public QuickRunHandoff Handoff { get; } = handoff;
    }
}
