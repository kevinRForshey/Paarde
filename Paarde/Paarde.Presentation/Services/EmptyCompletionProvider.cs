using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// specs/codemode-autocomplete T1: a provider that never suggests anything. It was the default
// registration until T2's DocumentMemberCompletionProvider; kept for a host or test that wants
// autocomplete off.
public sealed class EmptyCompletionProvider : ICompletionProvider
{
    public IReadOnlyList<CompletionItem> GetCompletions(string text, int caretOffset) => [];
}
