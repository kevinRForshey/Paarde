using System.Text.RegularExpressions;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// specs/codemode-autocomplete T2: the first real provider. It finds the identifier just before the
// "." at the caret (the "foo" in "foo.") and suggests every member the open document already uses on
// that identifier ("foo.Bar" elsewhere gives "Bar"). ICompletionProvider only gets text and a caret,
// so this has no language knowledge and can't tell code from comments or strings. For a first version
// that's acceptable: it only ever suggests words the user has already written.
public sealed class DocumentMemberCompletionProvider : ICompletionProvider
{
    public IReadOnlyList<CompletionItem> GetCompletions(string text, int caretOffset)
    {
        if (string.IsNullOrEmpty(text) || caretOffset < 1 || caretOffset > text.Length)
        {
            return [];
        }

        // Step back over a member that is already partly typed ("foo.Ba|") to reach the dot, so the
        // answer is the same whether the editor calls right after "." or a few letters later.
        var dot = caretOffset;
        while (dot > 0 && IsIdentifierPart(text[dot - 1]))
        {
            dot--;
        }

        dot--;
        if (dot < 1 || text[dot] != '.')
        {
            return [];
        }

        // The identifier before the dot. One that starts with a digit is a number ("1.5"), which has
        // no members.
        var start = dot;
        while (start > 0 && IsIdentifierPart(text[start - 1]))
        {
            start--;
        }

        if (start == dot || !IsIdentifierStart(text[start]))
        {
            return [];
        }

        var target = text[start..dot];
        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in MemberAccessPattern(target).Matches(text))
        {
            // Skip the access being typed right now, or a partly typed "Ba" would suggest itself.
            if (match.Index == start)
            {
                continue;
            }

            members.Add(match.Groups["member"].Value);
        }

        return members
            .OrderBy(m => m, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m, StringComparer.Ordinal)
            .Select(m => new CompletionItem(m, m, CompletionItemKind.Word))
            .ToList();
    }

    // "target.Member" where target isn't the end of a longer identifier ("myfoo.Bar" doesn't count for
    // "foo"). The character classes match IsIdentifierStart and IsIdentifierPart below.
    private static Regex MemberAccessPattern(string target) =>
        new(@"(?<![\p{L}\p{Nd}_])" + Regex.Escape(target) + @"\.(?<member>[\p{L}_][\p{L}\p{Nd}_]*)");

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
