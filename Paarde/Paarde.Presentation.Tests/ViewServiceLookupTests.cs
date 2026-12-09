using System.Text.RegularExpressions;

namespace Paarde.Presentation.Tests;

// CONTRIBUTING.md: a view's code-behind gets its view model from App.GetService, plus a few pieces
// of UI plumbing; anything that does real work (runners, stores, file services) is reached through
// the view model, where it can be tested. This fails when a view looks up anything else.
public partial class ViewServiceLookupTests
{
    private static readonly string[] FrontEnds = ["Paarde.Avalonia", "Paarde.WinUI"];

    // Pane widths (ResizablePaneHelper), the editor that owns "go to definition", and a logger for
    // UiTask.Run.
    private static readonly HashSet<string> UiPlumbing = new(StringComparer.Ordinal)
    {
        "ILocalSettingsService",
        "IActiveEditorContext",
    };

    [GeneratedRegex(@"App\.GetService<((?:[^<>]|<[^<>]*>)+)>\(\)")]
    private static partial Regex Lookup();

    [Fact]
    public void Views_OnlyLookUpViewModelsAndUiPlumbing()
    {
        var root = FindRepoRoot();
        var separator = Path.DirectorySeparatorChar;
        var problems = new List<string>();

        foreach (var frontEnd in FrontEnds.Select(f => Path.Combine(root, f)).Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(frontEnd, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                    || file.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
                    || Path.GetFileName(file).StartsWith("App.", StringComparison.Ordinal))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    foreach (Match match in Lookup().Matches(lines[i]))
                    {
                        var type = match.Groups[1].Value;
                        if (!IsAllowed(type))
                        {
                            problems.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: looks up {type}. Reach it through the view model instead.");
                        }
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory]
    [InlineData("ExplorerViewModel", true)]
    [InlineData("ILogger<ExplorerView>", true)]
    [InlineData("ILocalSettingsService", true)]
    [InlineData("ILlmRunner", false)]
    [InlineData("IPromptResultStore", false)]
    public void IsAllowed_KnowsTheRule(string type, bool expected) => Assert.Equal(expected, IsAllowed(type));

    private static bool IsAllowed(string type) =>
        type.EndsWith("ViewModel", StringComparison.Ordinal)
        || type.StartsWith("ILogger<", StringComparison.Ordinal)
        || UiPlumbing.Contains(type);

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Paarde.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Couldn't find Paarde.slnx above the test output folder.");
    }
}
