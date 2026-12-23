namespace Paarde.Presentation.Models;

// specs/codemode-autocomplete T5: the change CompletionViewModel.Commit hands back to the editor:
// replace Length characters starting at Start with NewText. The view model never touches the document
// itself, so it describes the edit and the editor view (T8) applies it.
public sealed record CompletionTextEdit(int Start, int Length, string NewText)
{
    // Where the caret goes after the edit: just past the inserted text.
    public int CaretOffset => Start + NewText.Length;

    // Applies the edit to a plain string. The editor applies it to its own document; this is for
    // callers (and tests) that only have the text.
    public string ApplyTo(string text) => text.Remove(Start, Length).Insert(Start, NewText);
}
