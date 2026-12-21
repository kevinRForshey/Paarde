using System.Text.RegularExpressions;

namespace Paarde.Presentation.Tests;

// specs/sdd-workflow T27 (R8.4, AC-7): no user-visible text names a page that no longer exists -
// the Prompt page, the Compose page/tab, or the Assistant panel. Scans the XAML of both shells
// (text-bearing attributes) and the string literals in Strings/Resources.cs and the view models.
// specs/code-mode T23 (NFR-5): the two modes are only "Spec mode" and "Code mode", never
// "Editor-focused", "Wizard mode" or "Vibe".
public partial class StaleWordingTests
{
    [GeneratedRegex(@"Prompt page|\bCompose\b|\bAssistant\b|Editor-focused|Wizard mode|\bVibe")]
    private static partial Regex Stale();

    [GeneratedRegex(@"\b(?:Text|Content|Header|ToolTip\.Tip|ToolTipService\.ToolTip|AutomationProperties\.Name|Message|Title|Watermark|PlaceholderText|Description)=""([^""{]*)""")]
    private static partial Regex TextAttribute();

    [GeneratedRegex(@"(?<![\w@$])""((?:[^""\\\n]|\\.)*)""")]
    private static partial Regex StringLiteral();

    [Fact]
    public void ViewsAndStrings_DontMentionRetiredPages()
    {
        var root = FindRepoRoot();
        var hits = new List<string>();

        var xaml = Files(root, "Paarde.Avalonia", "*.axaml");
        foreach (var file in xaml)
        {
            Scan(file, TextAttribute(), hits);
        }

        var sources = new[] { Path.Combine(root, "Paarde.Presentation", "Strings", "Resources.cs") }
            .Concat(Files(root, Path.Combine("Paarde.Presentation", "ViewModels"), "*.cs"));
        foreach (var file in sources)
        {
            Scan(file, StringLiteral(), hits);
        }

        Assert.Empty(hits);
    }

    [Theory]
    [InlineData("Pick one on the Prompt page.", true)]
    [InlineData("Compose", true)]
    [InlineData("Show the Assistant panel", true)]
    [InlineData("Switch to Editor-focused", true)]
    [InlineData("Back to Wizard mode", true)]
    [InlineData("Vibe coding", true)]
    [InlineData("Switch to Code mode", false)]
    [InlineData("Open a project", false)]
    [InlineData("ComposePanelControl", false)]
    public void TheCheck_CatchesTheOldNames(string text, bool stale) =>
        Assert.Equal(stale, Stale().IsMatch(text));

    private static void Scan(string file, Regex values, List<string> hits)
    {
        var lineNumber = 0;
        foreach (var line in File.ReadLines(file))
        {
            lineNumber++;
            if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in values.Matches(line))
            {
                if (Stale().IsMatch(match.Groups[1].Value))
                {
                    hits.Add($"{Path.GetFileName(file)}:{lineNumber}: {match.Value}");
                }
            }
        }
    }

    internal static IEnumerable<string> Files(string root, string project, string pattern)
    {
        var folder = Path.Combine(root, project);
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            : [];
    }

    internal static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Paarde.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (Paarde.slnx) not found.");
    }
}
