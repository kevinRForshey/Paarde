namespace Paarde.Presentation.Models;

// specs/codemode-autocomplete T1: what kind of thing a suggestion is, so the popup can show an icon
// for it. Word covers plain words picked up from the open document, which have no known kind.
public enum CompletionItemKind
{
    Word,
    Keyword,
    Method,
    Property,
    Field,
    Type,
}

// specs/codemode-autocomplete T1: one entry in the autocomplete popup. DisplayText is what the list
// shows; InsertText is what Commit (T5) writes into the document. They are separate so a provider can
// show more than it inserts (e.g. "Add(item)" shown, "Add" inserted).
public sealed record CompletionItem(string DisplayText, string InsertText, CompletionItemKind Kind);
