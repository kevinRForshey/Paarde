using System.Text;

namespace Paarde.Core.Specs;

// Names and starter text for a new spec (moved out of SpecStepViewModel; pure, so it lives in Core).
public static class SpecScaffold
{
    // A new spec's requirements.md: the template, with the user's description under its first
    // prompt when they gave one.
    public static string RequirementsStarter(string name, string description)
    {
        var template = SpecTemplates.Requirements(name);
        var text = description.Trim();
        const string marker = "<!-- What problem does this solve, and for whom? What exists today? -->";
        return text.Length == 0 || !template.Contains(marker) ? template : template.Replace(marker, marker + "\n\n" + text);
    }

    // specs/<slug>/tasks.md, with -2, -3… when the folder already exists.
    public static string NewSpecPath(string workingDirectory, string description)
    {
        var slug = Slug(description);
        var path = Path.Combine(workingDirectory, "specs", slug, "tasks.md");
        for (var i = 2; Directory.Exists(Path.GetDirectoryName(path)); i++)
        {
            path = Path.Combine(workingDirectory, "specs", $"{slug}-{i}", "tasks.md");
        }

        return path;
    }

    // The first few words, lower-case, joined by dashes ("Add a login page" → "add-a-login-page").
    public static string Slug(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }

            if (words.Count == 5)
            {
                break;
            }
        }

        if (current.Length > 0 && words.Count < 5)
        {
            words.Add(current.ToString());
        }

        return words.Count == 0 ? "new-feature" : string.Join('-', words);
    }
}
