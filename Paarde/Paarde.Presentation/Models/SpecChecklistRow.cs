namespace Paarde.Presentation.Models;

// One line of the guided flow's plain spec checklist (Spec step): a heading or a task, indented by
// Depth. IsHighlighted marks an open task while the spec is being reworked after a failed test.
// References are the requirement IDs the task cites (specs/sdd-workflow R3.4, R5.2).
public sealed record SpecChecklistRow(string Title, bool HasCheckbox, bool IsDone, bool IsHeading, int Depth, bool IsHighlighted)
{
    public IReadOnlyList<string> References { get; init; } = [];

    public bool HasReferences => References.Count > 0;

    // specs/spec-closed-loop R3.6: the changed requirement IDs that touch this done task while the
    // requirements are unapproved.
    public IReadOnlyList<string> ChangedRequirements { get; init; } = [];

    public bool HasRequirementChange => ChangedRequirements.Count > 0;

    public string RequirementChangeText => "Requirement changed: " + string.Join(", ", ChangedRequirements);

    public string ReferencesText => string.Join(" ", References);

    public double IndentWidth => Depth * 22;

    public bool IsTask => HasCheckbox && !IsHeading;

    public string Glyph => !HasCheckbox ? string.Empty : IsDone ? "☑" : "☐";
}
