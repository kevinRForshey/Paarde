using Paarde.Presentation.Models;

namespace Paarde.Presentation.Contracts.Services;

// specs/codemode-autocomplete T1: suggests completions for the Code mode editor. It works on plain
// text and an offset rather than an editor control, so it stays UI-agnostic and can be unit tested
// without Avalonia. The editor view (T7) calls it when "." is typed.
public interface ICompletionProvider
{
    // text is the whole document; caretOffset is the zero-based character index of the caret in it
    // (0..text.Length). Returns an empty list when there is nothing to suggest, never null.
    IReadOnlyList<CompletionItem> GetCompletions(string text, int caretOffset);
}
