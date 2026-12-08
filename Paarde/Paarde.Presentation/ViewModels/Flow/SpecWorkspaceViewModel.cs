using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/sdd-workflow T9, T11: the spec open in the Spec step. Holds its spec.json status and gate
// result, one SpecPhaseViewModel per phase, and a folder watcher so edits made outside Paarde show
// up (as Changed) without reopening. Approve / Unapprove / ConvertToFull write spec.json.
public sealed partial class SpecWorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly ISpecFolderWatcher? _watcher;
    private readonly Func<DateTimeOffset> _now;

    [ObservableProperty]
    private SpecPhaseViewModel selectedPhase;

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
            // Entering or leaving edit mode changes what the Spec step's big button does.
            phase.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SpecPhaseViewModel.IsEditing))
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

    public SpecStatus Status { get; private set; } = new();

    public GateResult Gate { get; private set; } = null!;

    public SpecKind Kind => Gate.Kind;

    public IReadOnlyList<SpecPhaseViewModel> Phases { get; }

    // The Tasks document as last read, for the Build step and progress counts.
    public SpecDocument? TasksDocument { get; private set; }

    public TraceabilityReport? Coverage { get; private set; }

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

    // The phase bar hides phases a quick spec or single document doesn't have (R2.9).
    public IEnumerable<SpecPhaseViewModel> VisiblePhases => Phases.Where(p => !p.IsSkipped);

    partial void OnSelectedPhaseChanged(SpecPhaseViewModel? oldValue, SpecPhaseViewModel newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        newValue.IsSelected = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Reload()
    {
        Status = Spec.FolderPath is { } folder ? SpecStatusFile.Read(folder) : new SpecStatus();
        var texts = Enum.GetValues<SpecPhase>().ToDictionary(p => p, p => Spec.PathFor(p) is { } path ? SpecGate.ReadFileOrNull(path) : null);
        Gate = SpecGate.Evaluate(Spec, Status, path => texts.FirstOrDefault(kv => Spec.PathFor(kv.Key) == path).Value);

        TasksDocument = texts[SpecPhase.Tasks] is { } tasksText ? SpecParser.Parse(tasksText) : null;
        Coverage = TasksDocument is not null && Gate.Kind == SpecKind.Full && texts[SpecPhase.Requirements] is { } req
            ? TraceabilityReport.Build(RequirementIndex.Parse(req), TasksDocument)
            : null;

        foreach (var phase in Phases)
        {
            phase.Update(Gate[phase.Phase], texts[phase.Phase], TasksDocument, phase.IsTasks ? Coverage : null, HighlightOpenTasks);
        }

        OnPropertyChanged(nameof(Gate));
        OnPropertyChanged(nameof(Kind));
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

    // R2.2, R2.5, R5.3: records the phase's current content hash in spec.json. Asks first when an
    // earlier phase changed after approval, or when Tasks leave requirements uncovered. Returns
    // whether the phase was approved.
    public async Task<bool> ApproveAsync(SpecPhase phase)
    {
        Reload();
        var state = Gate[phase];
        if (Kind == SpecKind.SingleDocument || Spec.FolderPath is not { } folder || state.IsLocked ||
            !SpecPhaseViewModel.IsApprovable(state) ||
            Spec.PathFor(phase) is not { } path || SpecGate.ReadFileOrNull(path) is not { } text)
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

        Status.Kind = Kind;
        Status.SetApproval(phase, new PhaseApproval(_now(), SpecContentHash.ComputeFor(phase, text)));
        if (!TryWriteStatus(folder))
        {
            return false;
        }

        Reload();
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
