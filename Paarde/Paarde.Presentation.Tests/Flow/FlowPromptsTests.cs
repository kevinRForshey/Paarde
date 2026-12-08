using Paarde.Core.Specs;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.Flow;

// specs/sdd-workflow T20 (R6.1): the Build and Fix prompts list tasks with IDs and ask for completedTasks.
public class FlowPromptsTests
{
    private static readonly BuildTask T3 = new("T3", "Parse the CSV", ["R1.1"]);

    [Fact]
    public void Implement_WithoutSpecDocuments_PointsAtTheFolder()
    {
        var prompt = FlowPrompts.Implement("/repo/specs/csv/tasks.md", "/repo", [T3]);

        Assert.StartsWith("Implement the open tasks in the spec specs/csv/tasks.md.", prompt);
        Assert.Contains("- [T3] Parse the CSV (covers R1.1)", prompt);
        Assert.Contains("Read the spec's requirements and design documents in the same folder, if there are any", prompt);
        Assert.EndsWith(FlowPrompts.CompletedTasksInstruction, prompt);
    }

    [Fact]
    public void Implement_WithOnlyRequirements_IncludesThemCut()
    {
        var requirements = new string('r', SpecPrompts.MaxUpstreamChars + 10);

        var prompt = FlowPrompts.Implement(null, "/repo", [T3], requirements, "  ");

        Assert.Contains("(none open)", prompt);
        Assert.Contains("The spec's requirements.md is below for context.", prompt);
        Assert.Contains("requirements.md is cut here", prompt);
        Assert.DoesNotContain("The spec's design.md:", prompt);
    }

    [Fact]
    public void Implement_TasksWithoutIds_DontAskForCompletedTasks()
    {
        var tasks = Enumerable.Range(1, 27).Select(i => new BuildTask(string.Empty, $"Item {i}", [])).ToList();

        var prompt = FlowPrompts.Implement("/repo/ROADMAP.md", string.Empty, tasks);

        Assert.Contains("spec /repo/ROADMAP.md.", prompt);
        Assert.Contains("- Item 25", prompt);
        Assert.DoesNotContain("- Item 26", prompt);
        Assert.Contains("- …and 2 more", prompt);
        Assert.DoesNotContain("completedTasks", prompt);
    }

    [Fact]
    public void Fix_ListsTheFailuresAndTheOpenTasks()
    {
        var prompt = FlowPrompts.Fix("/repo/specs/csv/tasks.md", "/repo", [("Build", "CS1002"), ("Tests", string.Empty)], [T3]);

        Assert.Contains("The work follows the spec specs/csv/tasks.md.", prompt);
        Assert.Contains("Check failed: Build", prompt);
        Assert.Contains("(no output)", prompt);
        Assert.Contains("Spec tasks that are still open:", prompt);
        Assert.Contains("- [T3] Parse the CSV (covers R1.1)", prompt);
        Assert.EndsWith(FlowPrompts.CompletedTasksInstruction, prompt);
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
