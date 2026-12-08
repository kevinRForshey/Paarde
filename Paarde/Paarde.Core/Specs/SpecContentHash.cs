using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Paarde.Core.Specs;

// specs/sdd-workflow R7.2: the hash an approval records. Line endings and trailing whitespace at
// the end of the file are normalized away so a checkout on another OS doesn't read as "Changed".
public static partial class SpecContentHash
{
    public static string Compute(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    // The hash for one phase. Ticking a task off isn't a change to the plan, so a Tasks document
    // is hashed with every checkbox read as open: building doesn't un-approve the task list.
    public static string ComputeFor(SpecPhase phase, string text) =>
        Compute(phase == SpecPhase.Tasks ? CheckedBox().Replace(text, "$1[ ]") : text);

    [GeneratedRegex(@"(?m)^(\s*(?:[-*+]|\d+[.)])\s+)\[[xX]\]")]
    private static partial Regex CheckedBox();
}
