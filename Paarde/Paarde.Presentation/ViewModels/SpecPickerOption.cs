using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Core.Specs;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels;

// One entry in the Spec step's picker: the spec's name and a compact phase summary (R1.3).
public sealed partial class SpecPickerOption : ObservableObject
{
    [ObservableProperty]
    private string summary = string.Empty;

    public SpecPickerOption(SpecFolder spec, GateResult gate)
    {
        Spec = spec;
        Key = SpecStepViewModel.SpecKey(spec);
        Update(gate);
    }

    public SpecFolder Spec { get; }

    internal string Key { get; }

    public string Name => Spec.Name;

    // Kept for hosts that bind the picker's text by this name.
    public string DisplayPath => Name;

    public string FullPath => Spec.FolderPath ?? Spec.TasksPath;

    public void Update(GateResult gate) => Summary = Summarize(gate);

    // "Requirements ✓ · Design ● · Tasks 3/8"; a single document is just "3/8 done".
    public static string Summarize(GateResult gate)
    {
        var tasks = gate.TaskCount > 0 ? $" {gate.DoneTaskCount}/{gate.TaskCount}" : string.Empty;
        if (gate.Kind == SpecKind.SingleDocument)
        {
            return gate.TaskCount > 0 ? $"{gate.DoneTaskCount}/{gate.TaskCount} done" : "No tasks";
        }

        // specs/spec-closed-loop R4.7, R4.9: "Done ✓" instead of the phases once closed; "Reopened" first after a change.
        var kind = gate.Kind == SpecKind.Quick ? "Quick · " : string.Empty;
        if (gate.IsClosed)
        {
            return kind + FlowGuidance.ClosureLabel(gate.Closure);
        }

        var parts = gate.Phases
            .Where(p => p.Status != PhaseStatus.Skipped)
            .Select(p => SpecPhaseViewModel.PhaseTitle(p.Phase) + " " + Glyph(p.Status) + (p.Phase == SpecPhase.Tasks ? tasks : string.Empty));
        return (gate.Closure == SpecClosure.Reopened ? "Reopened · " : string.Empty) + kind + string.Join(" · ", parts);
    }

    public override string ToString() => Name;

    private static string Glyph(PhaseStatus status) => status switch
    {
        PhaseStatus.Approved => "✓",
        PhaseStatus.Changed => "!",
        PhaseStatus.Draft => "●",
        _ => "○",
    };
}
