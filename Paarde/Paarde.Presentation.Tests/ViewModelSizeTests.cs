namespace Paarde.Presentation.Tests;

// CONTRIBUTING.md: a view model stays under 800 lines. The ones already over it are listed with
// their size on 2026-12-08 and may only shrink: when one gets smaller, lower its number here (or
// remove it once it's under the limit). Split row, tree or persistence logic into a helper class
// tested on its own, as ViewModels/SpecTodo/ does for SpecTodoViewModel.
public class ViewModelSizeTests
{
    private const int Limit = 800;

    private static readonly Dictionary<string, int> KnownLarge = new(StringComparer.Ordinal)
    {
        ["SpecTodoViewModel.cs"] = 1538,
        ["PromptViewModel.cs"] = 925,
        ["TutorialViewModel.cs"] = 841,
        ["SpecStepViewModel.cs"] = 837,
        ["TestViewModel.cs"] = 825,
    };

    [Fact]
    public void ViewModels_StayUnderTheLimit_AndKnownLargeOnesOnlyShrink()
    {
        var folder = Path.Combine(FindRepoRoot(), "Paarde.Presentation", "ViewModels");
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            var lines = File.ReadLines(file).Count();
            var cap = KnownLarge.GetValueOrDefault(name, Limit);
            if (lines > cap)
            {
                problems.Add($"{name}: {lines} lines (allowed {cap}). Move logic into a tested helper class.");
            }
            else if (KnownLarge.ContainsKey(name) && lines < cap)
            {
                problems.Add($"{name}: down to {lines} lines. Lower its entry in ViewModelSizeTests from {cap} to {Math.Max(lines, Limit)} (or remove it if under {Limit}).");
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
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
