namespace Paarde.Presentation.Models;

// specs/code-mode T12 (R5.2): the focused editor's selected text, with its 1-based first and last line.
public sealed record EditorSelection(int StartLine, int EndLine, string Text);
