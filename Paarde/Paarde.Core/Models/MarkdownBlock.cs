namespace Paarde.Core.Models;

public enum MarkdownBlockKind
{
    Heading,
    Paragraph,
    ListItem,
    Code,
    Quote,
    Rule,
    TableRow,
}

// One block of a whole Markdown document, for the Spec ToDo page's read-only preview.
//   Line      0-based source line the block starts on (matches SpecItem.SourceLine).
//   EndLine   0-based last source line of the block.
//   Level     heading level 1-6, or list nesting depth (0 = top level).
//   Marker    a list item's bullet or number ("•", "1."); null otherwise.
//   Checked   a task-list item's state; null when the item has no checkbox.
//   IsHeader  a table's header row.
//   Text      raw text for Code blocks (lines joined with '\n'); empty otherwise.
//   Spans     inline content for every kind but Code and Rule; table cells are separated by
//             CellSeparator text spans.
public sealed record MarkdownBlock(
    MarkdownBlockKind Kind,
    int Line,
    int EndLine,
    int Level,
    IReadOnlyList<MarkdownSpan> Spans,
    string Text = "",
    string? Marker = null,
    bool? Checked = null,
    bool IsHeader = false)
{
    public const string CellSeparator = "   │   ";
}
