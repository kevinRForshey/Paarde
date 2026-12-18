using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/sdd-workflow T9, T11: the spec open in the Spec step. Holds its spec.json status and gate
// result, one SpecPhaseViewModel per phase, and a folder watcher so edits made outside Paarde show
// up (as Changed) without reopening. Approve / Unapprove / ConvertToFull write spec.json.
// T16: drafts and revisions run through Drafter, one at a time; while one runs the phase bar is
// disabled (R3.8).
public sealed partial class SpecWorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISpecFolderWatcher? _watcher;
    private readonly Func<DateTimeOffset> _now;

    [ObservableProperty]
    private SpecPhaseViewModel selectedPhase;

    // The phase the agent is drafting or revising right now, if any.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDrafting), nameof(CanSelectPhase), nameof(DraftingText))]
    private SpecPhase? draftingPhase;

    private bool _draftingIsRevision;

    // specs/spec-closed-loop R2.7, NFR-7: the Trace tab, shown in place of the selected phase. The
    // phase keeps its selection underneath, so choosing any phase tab goes back to it.
    [ObservableProperty]
    private bool isTraceShown;

    public SpecWorkspaceViewModel(
        SpecFolder spec,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        ISpecFolderWatcher? watcher = null,
        Func<DateTimeOffset>? now = null)
    {
        Spec = spec;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _now = now ?? (() => DateTimeOffset.Now);
        Phases = [.. Enum.GetValues<SpecPhase>().Select(p => new SpecPhaseViewModel(this, p))];
        selectedPhase = Phases[^1];
        foreach (var phase in Phases)
        {
            // Entering or leaving edit mode, a proposal to review, or a failed draft changes what the
            // Spec step's big button does.
            phase.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(SpecPhaseViewModel.IsEditing) or nameof(SpecPhaseViewModel.ProposedText)
                    or nameof(SpecPhaseViewModel.DraftError) or nameof(SpecPhaseViewModel.ApprovalCheck))
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            };
        }

        Reload();
        SelectedPhase = this[Gate.SuggestedPhase];

        if (watcher is not null && spec.FolderPath is { } folder)
        {
            _watcher = watcher;
            _watcher.Changed += OnFolderChanged;
            _watcher.Watch(folder);
        }
    }

    // Raised after every reload, so the Spec step can refresh its headline and primary.
    public event EventHandler? Changed;

    public SpecFolder Spec { get; }

    // specs/ease-of-use R9.6: opens the task list in the checklist editor (the Spec step sets it).
    public System.Windows.Input.ICommand? OpenTaskEditor { get; init; }

    // specs/spec-closed-loop R3.4: asks what to do about done tasks when approved requirements
    // changed. Without it (or without recorded hashes) requirements are approved as before.
    public IChangeImpactDialog? ImpactDialog { get; init; }

    // Unticks done tasks and adds their dated notes (IFlowSpecSource.ReopenTasksAsync).
    public Func<IReadOnlyDictionary<string, string>, Task<int>>? ReopenTasks { get; init; }

    public SpecStatus Status { get; private set; } = new();

    public GateResult Gate { get; private set; } = null!;

    public SpecKind Kind => Gate.Kind;

    // specs/spec-closed-loop R4.7, R4.9: the Spec step's banner for a closed or reopened spec.
    public string? ClosureBannerTitle => Gate.Closure switch
    {
        SpecClosure.Reopened => "Reopened",
        SpecClosure.Done or SpecClosure.DoneWithExceptions => FlowGuidance.ClosureLabel(Gate.Closure),
        _ => null,
    };

    public string? ClosureBannerText => Gate.Closure switch
    {
        SpecClosure.Reopened => "Requirements changed since verification. Verify the spec again on the Test step to close it.",
        SpecClosure.Done or SpecClosure.DoneWithExceptions when Status.Verification?.ClosedAt is { } at =>
            $"Verified and closed on {at.ToLocalTime():d}. See {VerificationMarkdown.FileName} for the record.",
        _ => null,
    };

    public bool IsClosedBannerShown => Gate.IsClosed;

    public bool IsReopenedBannerShown => Gate.Closure == SpecClosure.Reopened;

    public IReadOnlyList<SpecPhaseViewModel> Phases { get; }

    // The Tasks document as last read, for the Build step and progress counts.
    public SpecDocument? TasksDocument { get; private set; }

    public TraceabilityReport? Coverage { get; private set; }

    // specs/spec-closed-loop R1.4: the requirements the Tasks quality check reads. Null when there's
    // no requirements document.
    public RequirementIndex? RequirementsIndex { get; private set; }

    // specs/spec-closed-loop R3.6: requirements that differ from their last approval while
    // requirements.md isn't approved, and the done tasks they touch. Null when no hashes were recorded
    // (a spec approved before per-requirement hashes), so the phase-wide Needs review stays.
    public IReadOnlyList<RequirementChange>? PendingRequirementChanges { get; private set; }

    public IReadOnlyList<AffectedTask> TasksTouchedByChanges { get; private set; } = [];

    internal IUiDispatcher Dispatcher => _dispatcher;

    // Highlights the open tasks while the spec is reworked after a failed test.
    public bool HighlightOpenTasks
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Reload();
            }
        }
    }

    public SpecPhaseViewModel this[SpecPhase phase] => Phases[(int)phase];

    // specs/enforced-code-review R4.2: asks a question before Approve when code review is enforced.
    // Null when there's no review (tests, hosts without it).
    public SpecApprovalChecks? ApprovalChecks { get; init; }

    // Runs drafts and revisions; null where there's no agent (then only Write it myself is offered).
    public SpecDraftRunner? Drafter { get; init; }

    // The project folder the agent runs in.
    public string? ProjectFolder { get; init; }

    // What the user said the feature is, for drafting a new spec's requirements (or a quick spec's
    // tasks).
    public string Description { get; set; } = string.Empty;

    public bool IsDrafting => DraftingPhase is not null;

    // R3.8: the phase bar is disabled while the agent works.
    public bool CanSelectPhase => !IsDrafting;

    public bool CanDraft => Drafter is not null && ProjectFolder is not null && Spec.FolderPath is not null && Kind != SpecKind.SingleDocument;

    // "The agent is writing the design…" / "The agent is revising the requirements…".
    public string? DraftingText => DraftingPhase is { } phase
        ? $"The agent is {(_draftingIsRevision ? "revising" : "writing")} the {SpecPhaseViewModel.PhaseTitle(phase).ToLowerInvariant()}…"
        : null;

    // The phase bar hides phases a quick spec or single document doesn't have (R2.9).
    public IEnumerable<SpecPhaseViewModel> VisiblePhases => Phases.Where(p => !p.IsSkipped);

    partial void OnDraftingPhaseChanged(SpecPhase? value)
    {
        foreach (var phase in Phases)
        {
            phase.OnDraftingChanged();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedPhaseChanged(SpecPhaseViewModel? oldValue, SpecPhaseViewModel newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        newValue.IsSelected = true;
        IsTraceShown = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnIsTraceShownChanged(bool value) => SelectedPhase.IsSelected = !value;

    [RelayCommand]
    private void ShowTrace() => IsTraceShown = true;

    public void Reload()
    {
        Status = Spec.FolderPath is { } folder ? SpecStatusFile.Read(folder) : new SpecStatus();
        var texts = Enum.GetValues<SpecPhase>().ToDictionary(p => p, p => Spec.PathFor(p) is { } path ? SpecGate.ReadFileOrNull(path) : null);
        Gate = SpecGate.Evaluate(Spec, Status, path => texts.FirstOrDefault(kv => Spec.PathFor(kv.Key) == path).Value);

        TasksDocument = texts[SpecPhase.Tasks] is { } tasksText ? SpecParser.Parse(tasksText) : null;
        RequirementsIndex = texts[SpecPhase.Requirements] is { } requirementsText ? RequirementIndex.Parse(requirementsText) : null;
        Coverage = TasksDocument is not null && Gate.Kind == SpecKind.Full && texts[SpecPhase.Requirements] is { } req
            ? TraceabilityReport.Build(RequirementIndex.Parse(req), TasksDocument)
            : null;

        PendingRequirementChanges = Status.RequirementHashes is { } recorded && RequirementsIndex is { } current &&
                                    Gate[SpecPhase.Requirements].Status != PhaseStatus.Approved
            ? RequirementDiff.Compare(recorded, Status.RequirementTexts, current)
            : null;
        TasksTouchedByChanges = PendingRequirementChanges is { Count: > 0 } changes && Coverage is { } coverage
            ? RequirementDiff.AffectedTasks(changes, coverage)
            : [];

        foreach (var phase in Phases)
        {
            phase.Update(Gate[phase.Phase], texts[phase.Phase], TasksDocument, phase.IsTasks ? Coverage : null, HighlightOpenTasks);
        }

        OnPropertyChanged(nameof(Gate));
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(ClosureBannerTitle));
        OnPropertyChanged(nameof(ClosureBannerText));
        OnPropertyChanged(nameof(IsClosedBannerShown));
        OnPropertyChanged(nameof(IsReopenedBannerShown));
        OnPropertyChanged(nameof(VisiblePhases));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Writes a phase document (creating the spec folder if needed) and reloads. Returns an error
    // message instead of throwing.
    internal string? WritePhase(SpecPhase phase, string text)
    {
        if (Spec.PathFor(phase) is not { } path)
        {
            return "This document has no separate phases.";
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Couldn't save {Path.GetFileName(path)}: {ex.Message}";
        }

        Reload();
        return null;
    }

    // R4.1–R4.3, R4.5: has the agent draft the phase (instruction null) or revise it. A new file is
    // written and shows as Draft; a document that already exists is never overwritten here: the
    // result is shown as a diff to accept or discard. Errors land on the phase. Returns whether the
    // agent produced a document.
    internal async Task<bool> DraftAsync(SpecPhaseViewModel target, string? instruction)
    {
        var phase = target.Phase;
        if (IsDrafting || !CanDraft || Spec.PathFor(phase) is not { } path)
        {
            return false;
        }

        var current = SpecGate.ReadFileOrNull(path);
        if (instruction is not null && current is null)
        {
            return false;
        }

        var prompt = BuildPrompt(phase, path, current, instruction);
        target.DraftError = null;
        _draftingIsRevision = instruction is not null;
        DraftingPhase = phase;
        SpecDraftResult result;
        try
        {
            result = await Drafter!.RunAsync(prompt, ProjectFolder!, path);
        }
        finally
        {
            DraftingPhase = null;
        }

        if (!result.Succeeded)
        {
            // Stopping is the user's choice, not an error: the phase goes back to how it was.
            target.DraftError = result.Cancelled ? null : result.Error;
            return false;
        }

        current = SpecGate.ReadFileOrNull(path);
        if (current is null)
        {
            if (WritePhase(phase, result.Content!) is { } error)
            {
                target.DraftError = error;
                return false;
            }

            return true;
        }

        if (current.ReplaceLineEndings() == result.Content!.ReplaceLineEndings())
        {
            target.DraftError = "The agent's version is the same as the current one.";
            return false;
        }

        target.ShowProposal(current, result.Content!);
        return true;
    }

    public void CancelDraft() => Drafter?.Cancel();

    private string BuildPrompt(SpecPhase phase, string path, string? current, string? instruction)
    {
        var relative = Path.GetRelativePath(ProjectFolder!, path).Replace('\\', '/');
        var requirements = Spec.PathFor(SpecPhase.Requirements) is { } r ? SpecGate.ReadFileOrNull(r) : null;
        var design = Spec.PathFor(SpecPhase.Design) is { } d ? SpecGate.ReadFileOrNull(d) : null;
        if (instruction is not null)
        {
            return SpecPrompts.Revise(phase, Spec.Name, current!, instruction, SpecPrompts.UpstreamFor(phase, requirements, design), relative);
        }

        return phase switch
        {
            SpecPhase.Requirements => SpecPrompts.Requirements(Spec.Name, Description, relative),
            SpecPhase.Design => SpecPrompts.Design(Spec.Name, requirements ?? string.Empty, relative),
            _ when Kind == SpecKind.Quick && !string.IsNullOrWhiteSpace(Description) => SpecPrompts.QuickTasks(Description, relative),
            _ when Kind == SpecKind.Quick => SpecPrompts.Tasks(Spec.Name, null, null, relative),
            _ => SpecPrompts.Tasks(Spec.Name, requirements, design, relative),
        };
    }

    // R2.2, R2.5, R5.3: records the phase's current content hash in spec.json. Asks first when an
    // earlier phase changed after approval, or when Tasks leave requirements uncovered. Returns
    // whether the phase was approved.
    public async Task<bool> ApproveAsync(SpecPhase phase)
    {
        Reload();
        var state = Gate[phase];
        if (IsDrafting || Kind == SpecKind.SingleDocument || Spec.FolderPath is not { } folder || state.IsLocked ||
            !SpecPhaseViewModel.IsApprovable(state) ||
            Spec.PathFor(phase) is not { } path || SpecGate.ReadFileOrNull(path) is not { } text)
        {
            return false;
        }

        if (NeedsApprovalQuestion(phase, path, text))
        {
            return false;
        }

        var title = SpecPhaseViewModel.PhaseTitle(phase);
        var changedUpstream = Gate.Phases.Where(p => p.Phase < phase && p.Status == PhaseStatus.Changed).ToList();
        if (changedUpstream.Count > 0)
        {
            var names = string.Join(" and ", changedUpstream.Select(p => SpecPhaseViewModel.PhaseTitle(p.Phase)));
            var verb = changedUpstream.Count == 1 ? "has" : "have";
            if (!await _dialogs.ConfirmAsync(
                    $"Approve {title.ToLowerInvariant()}?",
                    $"{names} {verb} changed since you approved {(changedUpstream.Count == 1 ? "it" : "them")}. Approve {title.ToLowerInvariant()} anyway?",
                    "Approve anyway",
                    "Cancel"))
            {
                return false;
            }
        }

        if (phase == SpecPhase.Tasks && Coverage is { HasGaps: true } coverage)
        {
            if (!await _dialogs.ConfirmAsync(
                    "Approve tasks with gaps?",
                    SpecPhaseViewModel.CoverageSummary(coverage) + " Approve the tasks anyway?",
                    "Approve anyway",
                    "Cancel"))
            {
                return false;
            }
        }

        // specs/spec-closed-loop R1.6: errors ask first; warnings never do.
        if (SpecLint.Check(phase, text, phase == SpecPhase.Tasks ? RequirementsIndex : null) is { HasErrors: true } lint)
        {
            var count = lint.ErrorCount == 1 ? "1 error" : $"{lint.ErrorCount} errors";
            if (!await _dialogs.ConfirmAsync(
                    $"Approve {title.ToLowerInvariant()} with errors?",
                    $"This document has {count}. Approve anyway?",
                    "Approve anyway",
                    "Cancel"))
            {
                return false;
            }
        }

        if (phase == SpecPhase.Requirements && !await ConfirmImpactAsync(text))
        {
            return false;
        }

        Status.Kind = Kind;
        Status.SetApproval(phase, new PhaseApproval(_now(), SpecContentHash.ComputeFor(phase, text)));
        if (phase == SpecPhase.Requirements)
        {
            // specs/spec-closed-loop R3.1: what each requirement said when it was approved. Unapproving
            // keeps these, so the next approval is compared with the last approved text.
            var index = RequirementIndex.Parse(text);
            Status.RequirementHashes = RequirementHashes.Compute(index);
            Status.RequirementTexts = RequirementHashes.Texts(index);
        }

        if (!TryWriteStatus(folder))
        {
            return false;
        }

        Reload();
        return true;
    }

    // specs/spec-closed-loop R3.4, R3.5: when requirements changed since their last approval, shows
    // what changed and which done tasks it touches. Returns false when the user cancels.
    private async Task<bool> ConfirmImpactAsync(string text)
    {
        if (ImpactDialog is not { } dialog || Status.RequirementHashes is not { } recorded)
        {
            return true;
        }

        var current = RequirementIndex.Parse(text);
        var changes = RequirementDiff.Compare(recorded, Status.RequirementTexts, current);
        if (changes.Count == 0)
        {
            return true;
        }

        var tasks = TasksDocument ?? SpecParser.Parse(string.Empty);
        var report = TraceabilityReport.Build(current, tasks);
        var impact = new ChangeImpactViewModel(
            changes,
            RequirementDiff.AffectedTasks(changes, report),
            TaskIdAssigner.Assign(tasks),
            TasksDocument is null ? [] : report.Uncovered,
            DateOnly.FromDateTime(_now().Date));

        switch (await dialog.ShowAsync(impact))
        {
            case ChangeImpactOutcome.Cancel:
                return false;
            case ChangeImpactOutcome.ReopenAndApprove when ReopenTasks is { } reopen && impact.NotesById() is { Count: > 0 } notes:
                await reopen(notes);
                break;
        }

        return true;
    }

    // specs/enforced-code-review R4.2, R4.3: shows the phase's quiz in place of Approve until it's
    // passed for this content. specs/clean-flow-ui R4.4: a pass brings Approve back; the user approves.
    private bool NeedsApprovalQuestion(SpecPhase phase, string path, string text)
    {
        var vm = this[phase];
        if (ApprovalChecks is not { } checks || !checks.IsRequired(path, phase, text))
        {
            vm.ApprovalCheck = null;
            return false;
        }

        if (vm.ApprovalCheck?.ContentHash == SpecApprovalChecks.HashOf(phase, text))
        {
            vm.ApprovalCheck.FocusCommand.Execute(null);
            return true;
        }

        var project = ProjectFolder ?? Path.GetDirectoryName(path)!;
        var relative = Path.GetRelativePath(project, path).Replace('\\', '/');
        var check = new SpecApprovalCheckViewModel(checks, phase, path, relative, text, project, () =>
        {
            vm.NotifyApprovalCheckPassed();
            Changed?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        });
        check.Quiz.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ReviewQuizViewModel.IsLoading) or nameof(ReviewQuizViewModel.Length) or nameof(ReviewQuizViewModel.IsBlocked))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
        vm.ApprovalCheck = check;
        _ = check.Quiz.LoadAsync();
        return true;
    }

    // R2.7: back to Draft; the document itself is untouched.
    public void Unapprove(SpecPhase phase)
    {
        if (Spec.FolderPath is not { } folder || Status.GetApproval(phase) is null)
        {
            return;
        }

        Status.Kind = Kind;
        Status.SetApproval(phase, null);
        TryWriteStatus(folder);
        Reload();
    }

    // R2.9: a quick spec grows Requirements and Design phases; its tasks stay as they are.
    public void ConvertToFull()
    {
        if (Kind != SpecKind.Quick || Spec.FolderPath is not { } folder)
        {
            return;
        }

        Status.Kind = SpecKind.Full;
        TryWriteStatus(folder);
        Reload();
        SelectedPhase = this[Gate.SuggestedPhase];
    }

    private bool TryWriteStatus(string folder)
    {
        try
        {
            SpecStatusFile.Write(folder, Status);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ = _dialogs.InfoAsync("Couldn't save the approval", ex.Message, "OK");
            return false;
        }
    }

    private void OnFolderChanged() => _dispatcher.Post(Reload);

    public void Dispose()
    {
        if (_watcher is not null)
        {
            _watcher.Changed -= OnFolderChanged;
            _watcher.Dispose();
        }
    }
}
