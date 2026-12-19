using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Review;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/sdd-workflow T9, T12: one phase of the open spec (R3.1–R3.5). Shows the phase document
// rendered, edits it in place, and approves / unapproves it through its workspace. The Tasks phase
// also carries the checklist with requirement chips and the coverage summary (R3.4, R5.2).
// T16: Draft and Revise with the agent (R4); a revision, or a re-draft of an existing document, is
// shown as a diff (ProposalDiff) to accept or discard.
public sealed partial class SpecPhaseViewModel : ObservableObject
{
    private readonly SpecWorkspaceViewModel _workspace;

    internal SpecPhaseViewModel(SpecWorkspaceViewModel workspace, SpecPhase phase)
    {
        _workspace = workspace;
        Phase = phase;
        Lint = new SpecLintViewModel(phase, workspace.Dispatcher, GoToLine);
    }

    // specs/spec-closed-loop R1.1: the quality check for this phase's document.
    public SpecLintViewModel Lint { get; }

    // The Check panel shows under the document and under the editor (R1.1).
    public bool ShowCheckPanel => (ShowDocument || IsEditing) && Lint.HasChecked;

    // R1.2: the view moves the editor caret to this 1-based line.
    public event EventHandler<int>? GoToLineRequested;

    private void GoToLine(int line)
    {
        if (!IsEditing)
        {
            if (!CanEdit)
            {
                return;
            }

            Edit();
        }

        GoToLineRequested?.Invoke(this, line);
    }

    partial void OnEditTextChanged(string value)
    {
        if (IsEditing)
        {
            Lint.Schedule(value, _workspace.RequirementsIndex);
        }
    }

    partial void OnIsEditingChanged(bool value)
    {
        if (!value)
        {
            Lint.CheckNow(DocumentText, _workspace.RequirementsIndex);
        }

        OnPropertyChanged(nameof(ShowCheckPanel));
    }

    public SpecPhase Phase { get; }

    // specs/enforced-code-review R4.2: the question to answer before this phase can be approved.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasApprovalCheck), nameof(ShowApprove))]
    private SpecApprovalCheckViewModel? approvalCheck;

    public bool HasApprovalCheck => ApprovalCheck is not null;

    // The Approve button, unless a quiz that isn't passed yet stands in its place.
    public bool ShowApprove => CanApprove && ApprovalCheck is not { IsPassed: false };

    internal void NotifyApprovalCheckPassed() => OnPropertyChanged(nameof(ShowApprove));

    public string Title => PhaseTitle(Phase);

    public string Purpose => FlowGuidance.PhasePurpose(Phase);

    public bool IsTasks => Phase == SpecPhase.Tasks;

    public bool IsDocumentPhase => !IsTasks;

    // R9.6: the Tasks phase's ⋯ menu also opens the checklist editor.
    public System.Windows.Input.ICommand? OpenTaskEditorCommand => IsTasks ? _workspace.OpenTaskEditor : null;

    public ObservableCollection<SpecChecklistRow> Checklist { get; } = [];

    public ObservableCollection<string> UncoveredRequirements { get; } = [];

    public ObservableCollection<string> UnknownReferences { get; } = [];

    // The agent's proposed document against the current one, line by line.
    public ObservableCollection<DiffLine> ProposalDiff { get; } = [];

    // What Try again repeats: null for a draft, otherwise the revise instruction.
    private string? _lastInstruction;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusChipText), nameof(StatusChipKind), nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove), nameof(ShowApprove),
        nameof(CanUnapprove), nameof(IsMissing), nameof(IsSkipped), nameof(ShowDocument), nameof(ShowCheckPanel), nameof(CanEdit), nameof(CanDraft),
        nameof(CanRevise), nameof(CanSendRevision))]
    private PhaseStatus status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove), nameof(ShowApprove), nameof(CanEdit), nameof(ShowDocument), nameof(ShowCheckPanel),
        nameof(CanDraft), nameof(CanRevise), nameof(CanSendRevision))]
    private bool isLocked;

    [ObservableProperty]
    private string? lockedReason;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusChipText), nameof(StatusChipKind), nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove), nameof(ShowApprove))]
    private bool needsReview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusChipText))]
    private PhaseApproval? approval;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DocumentBlocks), nameof(DisplayBlocks))]
    private string documentText = string.Empty;

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocument), nameof(ShowCheckPanel), nameof(CanApprove), nameof(ShowApprove), nameof(CanEdit), nameof(CanDraft), nameof(CanRevise),
        nameof(CanSendRevision))]
    private bool isEditing;

    [ObservableProperty]
    private string editText = string.Empty;

    // specs/ease-of-use R9.7: one quiet line ("Tasks cover 3 of 8 requirements"); which ones are
    // missing sits behind a "Show the gaps" expander (CoverageDetails), never a warning banner.
    [ObservableProperty]
    private string? coverageText;

    [ObservableProperty]
    private string? coverageDetails;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CoverageToggleText))]
    private bool showCoverageDetails;

    public string CoverageToggleText => ShowCoverageDetails ? "Hide the gaps" : "Show the gaps";

    [RelayCommand]
    private void ToggleCoverageDetails() => ShowCoverageDetails = !ShowCoverageDetails;

    [ObservableProperty]
    private bool hasCoverageGaps;

    [ObservableProperty]
    private string? progressText;

    // Tasks phase: leaf tasks done / in all (the rail's "Tasks 3/8", R9.4).
    public int DoneTaskCount { get; private set; }

    public int TaskCount { get; private set; }

    [ObservableProperty]
    private string? saveError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSendRevision))]
    private string reviseInstruction = string.Empty;

    // specs/clean-flow-ui R3.6: the instruction box is open (Ask for changes), in place of an Expander.
    [ObservableProperty]
    private bool isRevising;

    // R4.5: why the last draft or revision produced nothing, with Try again / Write it myself.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDraftError))]
    private string? draftError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProposal), nameof(ShowDocument), nameof(ShowCheckPanel), nameof(CanApprove), nameof(ShowApprove), nameof(CanEdit), nameof(CanDraft),
        nameof(CanRevise), nameof(CanSendRevision))]
    private string? proposedText;

    public IReadOnlyList<MarkdownBlock> DocumentBlocks => MarkdownBlockParser.Parse(DocumentText);

    // specs/clean-flow-ui R3.4: what the Spec step shows. A leading "# Requirements — todo" only
    // repeats the headline and the phase tab, so it's left out; the file keeps it.
    public IReadOnlyList<MarkdownBlock> DisplayBlocks
    {
        get
        {
            var blocks = DocumentBlocks;
            return blocks.Count > 0 && blocks[0] is { Kind: MarkdownBlockKind.Heading, Level: 1 } first
                && SpecPhaseHeading.IsRedundant(Phase, _workspace.Spec.Name, string.Concat(first.Spans.Select(s => s.Text)))
                ? [.. blocks.Skip(1)]
                : blocks;
        }
    }

    public bool IsMissing => Status == PhaseStatus.Missing;

    public bool IsSkipped => Status == PhaseStatus.Skipped;

    public bool ShowDocument => !IsEditing && !IsMissing && !IsSkipped && !HasProposal;

    // specs/ease-of-use R9.6: editing by hand isn't held back by the phase lock; the lock is about
    // drafting with the agent and approving, which build on the earlier phases.
    public bool CanEdit => !IsEditing && !IsSkipped && !IsMissing && !HasProposal && !_workspace.IsDrafting;

    public bool HasProposal => ProposedText is not null;

    public bool HasDraftError => !string.IsNullOrEmpty(DraftError);

    // This phase is the one the agent is working on.
    public bool IsBusy => _workspace.DraftingPhase == Phase;

    public bool CanSelect => !_workspace.IsDrafting;

    // R4.1: the agent can draft a phase that isn't locked; a draft over an existing document comes
    // back as a diff.
    public bool CanDraft => _workspace.CanDraft && !_workspace.IsDrafting && !IsLocked && !IsSkipped && !IsEditing && !HasProposal;

    // R4.3: revising needs a document to revise.
    public bool CanRevise => CanDraft && !IsMissing;

    public bool CanSendRevision => CanRevise && !string.IsNullOrWhiteSpace(ReviseInstruction);

    // Single documents are lists to work through, not phases to sign off.
    public bool CanApprove => !IsEditing && !IsLocked && !HasProposal && _workspace.Kind != SpecKind.SingleDocument &&
                              (Status is PhaseStatus.Draft or PhaseStatus.Changed || Status == PhaseStatus.Approved && NeedsReview);

    // Draft and Changed phases can be approved; so can an approved phase an earlier phase moved
    // under (approving it again clears Needs review).
    internal static bool IsApprovable(PhaseState state) =>
        state.Status is PhaseStatus.Draft or PhaseStatus.Changed || state.Status == PhaseStatus.Approved && state.NeedsReview;

    public bool CanUnapprove => Status is PhaseStatus.Approved or PhaseStatus.Changed;

    public bool CanConvertToFull => IsTasks && _workspace.Kind == SpecKind.Quick;

    public string StatusText => Status switch
    {
        PhaseStatus.Missing => "Not written yet",
        PhaseStatus.Draft => _workspace.Kind == SpecKind.SingleDocument ? "Task list" : "Draft – not approved yet",
        PhaseStatus.Approved when NeedsReview && RequirementChangeText is { } changed => $"{ApprovedText} · {changed}",
        PhaseStatus.Approved when NeedsReview => $"{ApprovedText} · an earlier phase changed, review it",
        PhaseStatus.Approved => ApprovedText,
        PhaseStatus.Changed => $"{ApprovedText} · changed since",
        _ => "Skipped (quick spec)",
    };

    // specs/clean-flow-ui R3.2: the short status on the phase card's chip; StatusText is its tooltip.
    public string StatusChipText => Status switch
    {
        PhaseStatus.Missing => "Not written",
        PhaseStatus.Draft => _workspace.Kind == SpecKind.SingleDocument ? "Task list" : "Draft",
        PhaseStatus.Approved when NeedsReview => "Needs review",
        PhaseStatus.Approved => Approval is { } a
            ? "Approved " + a.ApprovedAt.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture)
            : "Approved",
        PhaseStatus.Changed => "Changed since approval",
        _ => "Skipped",
    };

    // specs/spec-closed-loop R3.6: on the Tasks page, what changed in the requirements in place of
    // the phase-wide "an earlier phase changed". Null without recorded hashes, or when nothing differs.
    public string? RequirementChangeText
    {
        get
        {
            if (!IsTasks || _workspace.PendingRequirementChanges is not { Count: > 0 } changes)
            {
                return null;
            }

            var ids = string.Join(", ", changes.Select(c => c.Id));
            var changedWord = changes.Count == 1 ? "requirement changed" : "requirements changed";
            return _workspace.TasksTouchedByChanges.Count switch
            {
                0 => $"{changes.Count} {changedWord} ({ids}); no done task refers to {(changes.Count == 1 ? "it" : "them")}",
                1 => $"{changes.Count} {changedWord} ({ids}); 1 done task is marked",
                var n => $"{changes.Count} {changedWord} ({ids}); {n} done tasks are marked",
            };
        }
    }

    public StatusChipKind StatusChipKind => Status switch
    {
        PhaseStatus.Approved when NeedsReview => StatusChipKind.Caution,
        PhaseStatus.Approved => StatusChipKind.Success,
        PhaseStatus.Changed => StatusChipKind.Caution,
        _ => StatusChipKind.Neutral,
    };

    public string StatusGlyph =>
        IsLocked ? "🔒" :
        Status switch
        {
            PhaseStatus.Approved when NeedsReview => "!",
            PhaseStatus.Approved => "✓",
            PhaseStatus.Changed => "!",
            PhaseStatus.Draft => "●",
            PhaseStatus.Missing => "○",
            _ => "–",
        };

    // NFR-4: what a screen reader says for this phase's button in the phase bar.
    public string AccessibleName => $"{Title}, {StatusWord}";

    private string StatusWord =>
        IsLocked ? "locked" :
        Status switch
        {
            PhaseStatus.Approved when NeedsReview => "approved, needs review",
            PhaseStatus.Approved => "approved",
            PhaseStatus.Changed => "changed since approval",
            PhaseStatus.Draft => "draft",
            PhaseStatus.Missing => "not written",
            _ => "skipped",
        };

    private string ApprovedText => Approval is { } a
        ? "Approved " + a.ApprovedAt.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.CurrentCulture)
        : "Approved";

    public static string PhaseTitle(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => "Requirements",
        SpecPhase.Design => "Design",
        _ => "Tasks",
    };

    internal void Update(PhaseState state, string? text, SpecDocument? tasksDoc, TraceabilityReport? report, bool highlightOpen = false)
    {
        Status = state.Status;
        IsLocked = state.IsLocked;
        LockedReason = state.LockedReason;
        NeedsReview = state.NeedsReview;
        Approval = state.Approval;
        DocumentText = text ?? string.Empty;
        if (!IsEditing)
        {
            Lint.CheckNow(DocumentText, _workspace.RequirementsIndex);
            OnPropertyChanged(nameof(ShowCheckPanel));
        }

        if (ApprovalCheck is { } check && (check.ContentHash != SpecApprovalChecks.HashOf(Phase, DocumentText) || !CanApprove))
        {
            // The question was about content that's gone, or there's nothing to approve now.
            ApprovalCheck = null;
        }

        OnPropertyChanged(nameof(CanConvertToFull));
        OnPropertyChanged(nameof(CanApprove));
        OnPropertyChanged(nameof(ShowApprove));
        OnPropertyChanged(nameof(CanDraft));
        OnPropertyChanged(nameof(CanRevise));
        OnPropertyChanged(nameof(CanSendRevision));
        OnPropertyChanged(nameof(RequirementChangeText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusChipText));
        OnPropertyChanged(nameof(StatusChipKind));

        if (!IsTasks)
        {
            return;
        }

        Checklist.Clear();
        foreach (var row in tasksDoc is null ? [] : SpecChecklistBuilder.Build(tasksDoc, highlightOpen, report, _workspace.TasksTouchedByChanges))
        {
            Checklist.Add(row);
        }

        var leaves = tasksDoc is null ? [] : TaskIdAssigner.LeafTasks(tasksDoc);
        TaskCount = leaves.Count;
        DoneTaskCount = leaves.Count(t => t.Status == SpecItemStatus.Done);
        ProgressText = leaves.Count == 0 ? null : $"{DoneTaskCount} of {TaskCount} done";

        UncoveredRequirements.Clear();
        UnknownReferences.Clear();
        // R9.7: a list with no tasks yet has nothing to measure; "0 of 52 covered" only gets in the way.
        if (report is null || leaves.Count == 0 || report.RequirementCount == 0 && report.UnknownReferences.Count == 0)
        {
            CoverageText = null;
            CoverageDetails = null;
            HasCoverageGaps = false;
            return;
        }

        foreach (var id in report.Uncovered)
        {
            UncoveredRequirements.Add(id);
        }

        foreach (var (reference, task) in report.UnknownReferences)
        {
            UnknownReferences.Add($"{reference} (in “{task.Title}”)");
        }

        HasCoverageGaps = report.HasGaps;
        CoverageText = report.RequirementCount == 0
            ? null
            : $"Tasks cover {report.Covered.Count} of {report.RequirementCount} requirements.";
        CoverageDetails = report.HasGaps ? GapDetails(report) : null;
    }

    private static string GapDetails(TraceabilityReport report)
    {
        var parts = new List<string>();
        if (report.Uncovered.Count > 0)
        {
            parts.Add($"No task yet for: {string.Join(", ", report.Uncovered)}.");
        }

        if (report.UnknownReferences.Count > 0)
        {
            parts.Add($"Tasks refer to requirements that don't exist: {string.Join(", ", report.UnknownReferences.Select(u => u.Reference).Distinct())}.");
        }

        return string.Join(" ", parts);
    }

    internal static string CoverageSummary(TraceabilityReport report)
    {
        var text = $"{report.Covered.Count} of {report.RequirementCount} requirements covered";
        if (report.Uncovered.Count > 0)
        {
            text += $". Not covered: {string.Join(", ", report.Uncovered)}";
        }

        if (report.UnknownReferences.Count > 0)
        {
            text += $". Unknown references: {string.Join(", ", report.UnknownReferences.Select(u => u.Reference).Distinct())}";
        }

        return text + ".";
    }

    // The workspace started or finished a draft.
    internal void OnDraftingChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanSelect));
        OnPropertyChanged(nameof(CanDraft));
        OnPropertyChanged(nameof(CanRevise));
        OnPropertyChanged(nameof(CanSendRevision));
        OnPropertyChanged(nameof(CanEdit));
    }

    internal void ShowProposal(string current, string proposed)
    {
        ProposalDiff.Clear();
        foreach (var line in DiffBuilder.BuildLineDiff(current, proposed))
        {
            ProposalDiff.Add(line);
        }

        ProposedText = proposed;
    }

    [RelayCommand]
    private void Select()
    {
        if (CanSelect)
        {
            _workspace.SelectedPhase = this;
            _workspace.IsTraceShown = false;
        }
    }

    [RelayCommand]
    private async Task DraftAsync()
    {
        if (!CanDraft)
        {
            return;
        }

        _lastInstruction = null;
        await _workspace.DraftAsync(this, null);
    }

    [RelayCommand]
    private async Task ReviseAsync()
    {
        if (!CanSendRevision)
        {
            return;
        }

        _lastInstruction = ReviseInstruction.Trim();
        if (await _workspace.DraftAsync(this, _lastInstruction))
        {
            ReviseInstruction = string.Empty;
            IsRevising = false;
        }
    }

    [RelayCommand]
    private void AskForChanges()
    {
        if (CanRevise)
        {
            IsRevising = true;
        }
    }

    [RelayCommand]
    private void CancelRevise()
    {
        IsRevising = false;
        ReviseInstruction = string.Empty;
    }

    // R4.5: repeats the last draft or revision.
    [RelayCommand]
    private async Task TryAgainAsync()
    {
        if (!(_lastInstruction is null ? CanDraft : CanRevise))
        {
            return;
        }

        if (await _workspace.DraftAsync(this, _lastInstruction) && _lastInstruction is not null)
        {
            ReviseInstruction = string.Empty;
        }
    }

    // R4.2, R4.3: writes the agent's version over the current document.
    [RelayCommand]
    private void AcceptProposal()
    {
        if (ProposedText is not { } text)
        {
            return;
        }

        if (_workspace.WritePhase(Phase, text) is { } error)
        {
            DraftError = error;
            return;
        }

        DiscardProposal();
    }

    [RelayCommand]
    private void DiscardProposal()
    {
        ProposedText = null;
        ProposalDiff.Clear();
    }

    [RelayCommand]
    private void Edit()
    {
        if (IsSkipped || IsMissing)
        {
            return;
        }

        EditText = DocumentText;
        SaveError = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        SaveError = null;
    }

    [RelayCommand]
    private void SaveEdit()
    {
        if (_workspace.WritePhase(Phase, EditText) is { } error)
        {
            SaveError = error;
            return;
        }

        IsEditing = false;
        SaveError = null;
    }

    // Creates the phase document from its template and opens it for editing.
    [RelayCommand]
    private void WriteFromTemplate()
    {
        DraftError = null;
        if (!IsMissing || _workspace.IsDrafting)
        {
            return;
        }

        if (_workspace.WritePhase(Phase, SpecTemplates.For(Phase, _workspace.Spec.Name)) is { } error)
        {
            SaveError = error;
            return;
        }

        Edit();
    }

    [RelayCommand]
    private Task Approve() => _workspace.ApproveAsync(Phase);

    [RelayCommand]
    private void Unapprove() => _workspace.Unapprove(Phase);

    [RelayCommand]
    private void ConvertToFull() => _workspace.ConvertToFull();
}

// specs/clean-flow-ui R3.2: the colour of a phase's status chip.
public enum StatusChipKind
{
    Neutral,
    Success,
    Caution,
}
