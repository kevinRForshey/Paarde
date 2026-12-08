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

namespace Paarde.Presentation.ViewModels.Flow;

// specs/sdd-workflow T9, T12: one phase of the open spec (R3.1–R3.5). Shows the phase document
// rendered, edits it in place, and approves / unapproves it through its workspace. The Tasks phase
// also carries the checklist with requirement chips and the coverage summary (R3.4, R5.2).
public sealed partial class SpecPhaseViewModel : ObservableObject
{
    private readonly SpecWorkspaceViewModel _workspace;

    internal SpecPhaseViewModel(SpecWorkspaceViewModel workspace, SpecPhase phase)
    {
        _workspace = workspace;
        Phase = phase;
    }

    public SpecPhase Phase { get; }

    public string Title => PhaseTitle(Phase);

    public string Purpose => FlowGuidance.PhasePurpose(Phase);

    public bool IsTasks => Phase == SpecPhase.Tasks;

    public bool IsDocumentPhase => !IsTasks;

    public ObservableCollection<SpecChecklistRow> Checklist { get; } = [];

    public ObservableCollection<string> UncoveredRequirements { get; } = [];

    public ObservableCollection<string> UnknownReferences { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove),
        nameof(CanUnapprove), nameof(IsMissing), nameof(IsSkipped), nameof(ShowDocument), nameof(CanEdit))]
    private PhaseStatus status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove), nameof(CanEdit), nameof(ShowDocument))]
    private bool isLocked;

    [ObservableProperty]
    private string? lockedReason;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusGlyph), nameof(AccessibleName), nameof(CanApprove))]
    private bool needsReview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private PhaseApproval? approval;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DocumentBlocks))]
    private string documentText = string.Empty;

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDocument), nameof(CanApprove), nameof(CanEdit))]
    private bool isEditing;

    [ObservableProperty]
    private string editText = string.Empty;

    [ObservableProperty]
    private string? coverageText;

    [ObservableProperty]
    private bool hasCoverageGaps;

    [ObservableProperty]
    private string? progressText;

    [ObservableProperty]
    private string? saveError;

    public IReadOnlyList<MarkdownBlock> DocumentBlocks => MarkdownBlockParser.Parse(DocumentText);

    public bool IsMissing => Status == PhaseStatus.Missing;

    public bool IsSkipped => Status == PhaseStatus.Skipped;

    public bool ShowDocument => !IsEditing && !IsMissing && !IsSkipped;

    public bool CanEdit => !IsEditing && !IsSkipped && !IsLocked && !IsMissing;

    // Single documents are lists to work through, not phases to sign off.
    public bool CanApprove => !IsEditing && !IsLocked && _workspace.Kind != SpecKind.SingleDocument &&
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
        PhaseStatus.Approved when NeedsReview => $"{ApprovedText} · an earlier phase changed, review it",
        PhaseStatus.Approved => ApprovedText,
        PhaseStatus.Changed => $"{ApprovedText} · changed since",
        _ => "Skipped (quick spec)",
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
        OnPropertyChanged(nameof(CanConvertToFull));
        OnPropertyChanged(nameof(CanApprove));
        OnPropertyChanged(nameof(StatusText));

        if (!IsTasks)
        {
            return;
        }

        Checklist.Clear();
        foreach (var row in tasksDoc is null ? [] : SpecChecklistBuilder.Build(tasksDoc, highlightOpen, report))
        {
            Checklist.Add(row);
        }

        var leaves = tasksDoc is null ? [] : TaskIdAssigner.LeafTasks(tasksDoc);
        ProgressText = leaves.Count == 0 ? null : $"{leaves.Count(t => t.Status == SpecItemStatus.Done)} of {leaves.Count} done";

        UncoveredRequirements.Clear();
        UnknownReferences.Clear();
        if (report is null || report.RequirementCount == 0 && report.UnknownReferences.Count == 0)
        {
            CoverageText = null;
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
        CoverageText = CoverageSummary(report);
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

    [RelayCommand]
    private void Select() => _workspace.SelectedPhase = this;

    [RelayCommand]
    private void Edit()
    {
        if (IsSkipped || IsLocked)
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
        if (!IsMissing || IsLocked)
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
