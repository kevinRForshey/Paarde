using Paarde.Core.Helpers;
using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T34 (R10.1): Paarde's own specs/ folders still load as specs - each one is found
// and grouped as a folder, and its documents, task IDs, traceability and spec.json all parse.
public class RepoSpecsLoadTests
{
    [Fact]
    public void EveryRepoSpecFolder_LoadsAsASpec()
    {
        var root = FindRepoRoot();
        var expected = Directory.GetDirectories(Path.Combine(root, "specs"))
            .Where(dir => Directory.EnumerateFiles(dir, "*.md").Any())
            .Select(Path.GetFileName)
            .Order()
            .ToList();

        var found = SpecFolderDiscovery.Group(root, SpecFileDiscovery.Discover(root))
            .Where(spec => spec.FolderPath is not null)
            .ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(expected, found.Select(spec => spec.Name).Order());

        foreach (var spec in found)
        {
            // A spec still in Requirements or Design has no tasks.md yet - that's a valid state.
            var index = File.Exists(spec.RequirementsPath)
                ? RequirementIndex.Parse(File.ReadAllText(spec.RequirementsPath))
                : RequirementIndex.Empty;
            if (File.Exists(spec.TasksPath))
            {
                var tasks = SpecParser.Parse(File.ReadAllText(spec.TasksPath));
                TaskIdAssigner.Assign(tasks);
                TraceabilityReport.Build(index, tasks);
            }

            SpecStatusFile.Read(spec.FolderPath!);
        }
    }

    // Paarde's own specs are an SDD example (R10.2): the two older flow epics say what became of
    // every task, so neither shows an open task without a note.
    [Theory]
    [InlineData("spec-driven-flow")]
    [InlineData("guided-flow")]
    public void OlderFlowSpecs_SayWhatBecameOfEachTask(string name)
    {
        var lines = File.ReadAllLines(Path.Combine(FindRepoRoot(), "specs", name, "tasks.md"));

        var tasks = lines.Select((line, i) => (line, i)).Where(t => t.line.StartsWith("- [", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(tasks);
        foreach (var (line, i) in tasks)
        {
            var block = lines.Skip(i + 1).TakeWhile(l => l.Trim().Length > 0 && !l.StartsWith("- [", StringComparison.Ordinal) && !l.StartsWith('#'));
            Assert.True(block.Any(l => l.TrimStart().StartsWith("_2026-", StringComparison.Ordinal)), $"{name}: no status note for '{line}'");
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

        throw new InvalidOperationException("Repository root (Paarde.slnx) not found.");
    }
}
