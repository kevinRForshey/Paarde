using System.Security.Cryptography;
using System.Text;

namespace Paarde.Core.Specs;

// specs/sdd-workflow R7.2: the hash an approval records. Line endings and trailing whitespace at
// the end of the file are normalized away so a checkout on another OS doesn't read as "Changed".
public static class SpecContentHash
{
    public static string Compute(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
