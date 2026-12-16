using Paarde.Core.Specs;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.Flow;

// specs/sdd-workflow T20 (R6.1): the Build prompt builds one task (with its ID) at a time; Fix only fixes.
public class FlowPromptsTests
{
    private static readonly BuildTask T3 = new("T3", "Parse the CSV", ["R1.1"]);

    [Fact]
    public void Implement_WithoutSpecDocuments_PointsAtTheFolder()
    {
        var prompt = FlowPrompts.Implement("/repo/specs/csv/tasks.md", "/repo", [T3]);

        Assert.StartsWith("Implement one task from the spec specs/csv/tasks.md:", prompt);
        Assert.Contains("- [T3] Parse the CSV (covers R1.1)", prompt);
        Assert.Contains("Build only this task.", prompt);
        Assert.DoesNotContain("Later tasks", prompt);
        Assert.Contains("Read the spec's requirements and design documents in the same folder, if there are any", prompt);
        Assert.EndsWith("include its ID (T3) in `completedTasks`.", prompt);
    }

    [Fact]
    public void Implement_WithOnlyRequirements_IncludesThemCut()
    {
        var requirements = new string('r', SpecPrompts.MaxUpstreamChars + 10);

        var prompt = FlowPrompts.Implement(null, "/repo", [T3], requirements, "  ");

        Assert.Contains("spec (none open):", prompt);
        Assert.Contains("The spec's requirements.md is below for context.", prompt);
        Assert.Contains("requirements.md is cut here", prompt);
        Assert.DoesNotContain("The spec's design.md:", prompt);
    }

    [Fact]
    public void Implement_BuildsOnlyTheFirstTask_AndListsTheRestAsLater()
    {
        var tasks = Enumerable.Range(1, 27).Select(i => new BuildTask(string.Empty, $"Item {i}", [])).ToList();

        var prompt = FlowPrompts.Implement("/repo/ROADMAP.md", string.Empty, tasks);

        Assert.StartsWith("Implement one task from the spec /repo/ROADMAP.md:\n- Item 1", prompt.ReplaceLineEndings("\n"));
        Assert.Contains("Later tasks (for context only, don't build these now):", prompt);
        Assert.Contains("- Item 26", prompt);
        Assert.DoesNotContain("- Item 27", prompt);
        Assert.Contains("- …and 1 more", prompt);
        Assert.DoesNotContain("completedTasks", prompt);
    }

    [Fact]
    public void Implement_WithNoTasks_IsEmpty()
    {
        Assert.Equal(string.Empty, FlowPrompts.Implement("/repo/tasks.md", "/repo", []));
    }

    [Fact]
    public void TaskTitle_NamesTheTask()
    {
        Assert.Equal("Build T3: Parse the CSV", FlowPrompts.TaskTitle(T3));
        Assert.Equal("Build: Polish", FlowPrompts.TaskTitle(new BuildTask(string.Empty, "Polish", [])));
    }

    [Fact]
    public void Fix_ListsTheFailuresAndTheOpenTasks()
    {
        var prompt = FlowPrompts.Fix("/repo/specs/csv/tasks.md", "/repo", [("Build", "CS1002"), ("Tests", string.Empty)], [T3]);

        Assert.Contains("The work follows the spec specs/csv/tasks.md.", prompt);
        Assert.Contains("Check failed: Build", prompt);
        Assert.Contains("(no output)", prompt);
        Assert.Contains("Only fix these failures. Don't start any open spec task", prompt);
        Assert.Contains("Spec tasks that are still open (for context only):", prompt);
        Assert.Contains("- [T3] Parse the CSV (covers R1.1)", prompt);
        Assert.DoesNotContain("completedTasks", prompt);
    }

    [Fact]
    public void Fix_WithoutASpecOrTasks_IsJustTheFailures()
    {
        var prompt = FlowPrompts.Fix(null, "/repo", [("Build", "boom")], []);

        Assert.DoesNotContain("follows the spec", prompt);
        Assert.DoesNotContain("still open", prompt);
        Assert.DoesNotContain("completedTasks", prompt);
    }

    [Fact]
    public void Lines_ShowTheIdAndCoverage()
    {
        Assert.Equal("[T3] Parse the CSV (covers R1.1)", FlowPrompts.Line(T3));
        Assert.Equal("T3 Parse the CSV · R1.1", FlowPrompts.SummaryLine(T3));
        Assert.Equal("Polish", FlowPrompts.Line(new BuildTask(string.Empty, "Polish", [])));
        Assert.Equal("Polish", FlowPrompts.SummaryLine(new BuildTask(string.Empty, "Polish", [])));
    }
}
