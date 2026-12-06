namespace Paarde.Presentation.Models;

// One line of the guided flow's plain spec checklist (Spec step): a heading or a task, indented by
// Depth. IsHighlighted marks an open task while the spec is being reworked after a failed test.
public sealed record SpecChecklistRow(string Title, bool HasCheckbox, bool IsDone, bool IsHeading, int Depth, bool IsHighlighted)
{
    public double IndentWidth => Depth * 22;

    public bool IsTask => HasCheckbox && !IsHeading;

    public string Glyph => !HasCheckbox ? string.Empty : IsDone ? "☑" : "☐";
}
