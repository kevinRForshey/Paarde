using System.Text.RegularExpressions;

namespace Paarde.Presentation.Tests;

// docs/adr/0006: scans the app's source (Core, Presentation, Avalonia and WinUI) for the two
// patterns the policy restricts, so it doesn't rely on code review alone:
//   - every `async void` method wraps its whole body in try/catch (an escaping exception would
//     crash the app), and no event is subscribed with an async lambda (UiTask.Run instead);
//   - every broad catch (`catch (Exception)` with no `when` filter, or a bare `catch`) has a
//     comment directly above it or as its first line, saying why it's broad.
public partial class ErrorHandlingPolicyTests
{
    private static readonly string[] Projects = ["Paarde.Core", "Paarde.Presentation", "Paarde.Avalonia", "Paarde.WinUI"];

    [GeneratedRegex(@"\basync\s+void\s+\w+\s*\(")]
    private static partial Regex AsyncVoid();

    // `x += async (s, e) => ...` is an async void with no place for the guard.
    [GeneratedRegex(@"\+=\s*async\b")]
    private static partial Regex AsyncLambdaHandler();

    [GeneratedRegex(@"^\s*catch\s*(\(\s*(System\.)?Exception(\s+\w+)?\s*\))?\s*$")]
    private static partial Regex BroadCatch();

    [Fact]
    public void AsyncVoidMethods_WrapTheirWholeBodyInTry()
    {
        var hits = new List<string>();
        foreach (var (file, lines) in Sources())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (IsComment(lines[i]) || !AsyncVoid().IsMatch(lines[i]))
                {
                    continue;
                }

                if (!BodyStartsWithTry(lines, i))
                {
                    hits.Add($"{file}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(hits.Count == 0, "ADR 6 violations:\n" + string.Join("\n", hits));
    }

    [Fact]
    public void EventHandlers_AreNeverAsyncLambdas()
    {
        var hits = new List<string>();
        foreach (var (file, lines) in Sources())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (!IsComment(lines[i]) && AsyncLambdaHandler().IsMatch(lines[i]))
                {
                    hits.Add($"{file}:{i + 1}: {lines[i].Trim()} (use UiTask.Run or a named handler)");
                }
            }
        }

        Assert.True(hits.Count == 0, "ADR 6 violations:\n" + string.Join("\n", hits));
    }

    [Fact]
    public void BroadCatches_SayWhyTheyAreBroad()
    {
        var hits = new List<string>();
        foreach (var (file, lines) in Sources())
        {
            for (var i = 0; i < lines.Length; i++)
            {
                if (BroadCatch().IsMatch(lines[i]) && !HasReason(lines, i))
                {
                    hits.Add($"{file}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(hits.Count == 0, "ADR 6 violations:\n" + string.Join("\n", hits));
    }

    [Theory]
    [InlineData("        catch (Exception ex)", true)]
    [InlineData("        catch (System.Exception)", true)]
    [InlineData("        catch", true)]
    [InlineData("        catch (Exception ex) when (ex is IOException)", false)]
    [InlineData("        catch (IOException ex)", false)]
    public void TheCatchCheck_MatchesOnlyBroadCatches(string line, bool broad) =>
        Assert.Equal(broad, BroadCatch().IsMatch(line));

    [Fact]
    public void TheAsyncVoidCheck_RejectsExpressionBodiesAndUnguardedBlocks()
    {
        Assert.False(BodyStartsWithTry(["public async void Save() => await x;"], 0));
        Assert.False(BodyStartsWithTry(["private async void Load()", "{", "    await x;", "}"], 0));
        Assert.True(BodyStartsWithTry(["private async void Load()", "{", "    // why", "    try", "    {"], 0));
        Assert.True(BodyStartsWithTry(["private async void Load(", "    int a)", "{", "    try"], 0));
    }

    // The first statement after the method's opening brace is `try`. Comments and blank lines are
    // skipped; an expression body (=>) never passes.
    private static bool BodyStartsWithTry(string[] lines, int signature)
    {
        var i = signature;
        for (; i < lines.Length && !lines[i].Contains('{', StringComparison.Ordinal); i++)
        {
            if (lines[i].Contains("=>", StringComparison.Ordinal))
            {
                return false;
            }
        }

        for (i++; i < lines.Length; i++)
        {
            var text = lines[i].Trim();
            if (text.Length == 0 || IsComment(text))
            {
                continue;
            }

            return text == "try";
        }

        return false;
    }

    // A comment on the line above the catch (comments may stack), or as the first line inside it.
    private static bool HasReason(string[] lines, int catchLine) =>
        (catchLine > 0 && IsComment(lines[catchLine - 1]))
        || (catchLine + 2 < lines.Length && lines[catchLine + 1].Trim() == "{" && IsComment(lines[catchLine + 2]));

    private static bool IsComment(string line) => line.TrimStart().StartsWith("//", StringComparison.Ordinal);

    private static IEnumerable<(string File, string[] Lines)> Sources()
    {
        var root = FindRepoRoot();
        var separator = Path.DirectorySeparatorChar;
        foreach (var project in Projects)
        {
            var folder = Path.Combine(root, project);
            Assert.True(project == "Paarde.WinUI" || Directory.Exists(folder), $"Missing {folder}");
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                    || file.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return (Path.GetRelativePath(root, file), File.ReadAllLines(file));
            }
        }
    }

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
