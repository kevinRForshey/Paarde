namespace Paarde.Core.Specs;

// specs/clean-flow-ui R3.4: whether a phase document's leading "# …" heading only repeats what the
// Spec step already shows (the phase, and maybe the spec's name), so the page can leave it out.
// "# Requirements — Command palette & Quick Open" names the feature, so it stays.
public static class SpecPhaseHeading
{
    private static readonly string[] Separators = [" — ", " – ", " - ", ": "];

    public static bool IsRedundant(SpecPhase phase, string specName, string headingText)
    {
        var text = headingText.Trim();
        var name = phase switch
        {
            SpecPhase.Requirements => "Requirements",
            SpecPhase.Design => "Design",
            _ => "Tasks",
        };

        if (text.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!text.StartsWith(name, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = text[name.Length..];
        foreach (var separator in Separators)
        {
            if (rest.StartsWith(separator, StringComparison.Ordinal))
            {
                return Slug(rest[separator.Length..]) == Slug(specName);
            }
        }

        return false;
    }

    // "Build and run", "build-and-run" and "build_and_run" all name the same spec folder.
    private static string Slug(string text)
    {
        var chars = text.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-');
        return string.Join('-', new string([.. chars]).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }
}
