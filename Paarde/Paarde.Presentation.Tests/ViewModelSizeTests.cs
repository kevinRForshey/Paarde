namespace Paarde.Presentation.Tests;

// CONTRIBUTING.md: every file under ViewModels/ stays under 800 lines. When one grows past it,
// move row, tree, persistence or command-running logic into a helper class tested on its own, as
// ViewModels/SpecTodo/, Prompt/ and Tutorial/ do.
public class ViewModelSizeTests
{
    private const int Limit = 800;

    [Fact]
    public void ViewModels_StayUnderTheLimit()
    {
        var folder = Path.Combine(FindRepoRoot(), "Paarde.Presentation", "ViewModels");
        var problems = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetFileName(file), Lines: File.ReadLines(file).Count()))
            .Where(f => f.Lines > Limit)
            .Select(f => $"{f.Name}: {f.Lines} lines (limit {Limit}). Move logic into a tested helper class.")
            .ToList();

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
