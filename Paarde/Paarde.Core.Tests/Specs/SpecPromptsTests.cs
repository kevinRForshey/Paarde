using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T15 (R4.1, R4.3): the drafting and revising prompts.
public class SpecPromptsTests
{
    private const string Req = "# R\n### R1 — List\n- **R1.1** Show items.\n";
    private const string Design = "# D\nA list view.\n";

    [Fact]
    public void Requirements_AsksForOneFileWithTheDescriptionAndTemplate()
    {
        var prompt = SpecPrompts.Requirements("todo", "  A todo list  ", "specs/todo/requirements.md");

        Assert.StartsWith("Write the requirements for \"todo\" as one new Markdown file at specs/todo/requirements.md.", prompt);
        Assert.Contains("don't write code", prompt);
        Assert.Contains("A todo list", prompt);
        Assert.DoesNotContain("  A todo list", prompt);
        Assert.Contains("- **R1.1**", prompt);
        Assert.Contains(SpecTemplates.For(SpecPhase.Requirements, "{name}").TrimEnd(), prompt);
    }

    [Fact]
    public void Requirements_WithoutADescription_InfersFromTheName()
    {
        var prompt = SpecPrompts.Requirements("todo", " ", "r.md");

        Assert.Contains("(no description given: infer the feature from the spec name)", prompt);
    }

    [Fact]
    public void Design_IncludesTheApprovedRequirements()
    {
        var prompt = SpecPrompts.Design("todo", Req, "specs/todo/design.md");

        Assert.StartsWith("Write the design for \"todo\"", prompt);
        Assert.Contains("The approved requirements.md:", prompt);
        Assert.Contains("Show items.", prompt);
        Assert.Contains("````markdown", prompt);
        Assert.Contains(SpecTemplates.For(SpecPhase.Design, "{name}").TrimEnd(), prompt);
    }

    [Fact]
    public void Tasks_IncludesWhicheverUpstreamDocumentsExist()
    {
        var both = SpecPrompts.Tasks("todo", Req, Design, "t.md");
        var none = SpecPrompts.Tasks("todo", null, null, "t.md");

        Assert.StartsWith("Write the task list for \"todo\"", both);
        Assert.Contains("The approved requirements.md:", both);
        Assert.Contains("The approved design.md:", both);
        Assert.Contains("_(R1.2, R3)_", both);
        Assert.DoesNotContain("The approved", none);
        Assert.Contains(SpecTemplates.For(SpecPhase.Tasks, "{name}").TrimEnd(), none);
    }

    [Fact]
    public void QuickTasks_IsAChecklistFromTheDescription()
    {
        var prompt = SpecPrompts.QuickTasks("  CSV to JSON ", "specs/csv/tasks.md");

        Assert.Contains("one new Markdown file at specs/csv/tasks.md", prompt);
        Assert.Contains("## Tasks", prompt);
        Assert.EndsWith("CSV to JSON", prompt);
    }

    [Fact]
    public void Revise_HasTheInstructionCurrentDocumentAndUpstream()
    {
        var prompt = SpecPrompts.Revise(SpecPhase.Design, "todo", Design, "  Add paging ",
            SpecPrompts.UpstreamFor(SpecPhase.Design, Req, Design), "specs/todo/design.md");

        Assert.StartsWith("Revise the design for \"todo\" in specs/todo/design.md.", prompt);
        Assert.Contains("Instruction:", prompt);
        Assert.Contains("Add paging", prompt);
        Assert.DoesNotContain("  Add paging", prompt);
        Assert.Contains("The current document:", prompt);
        Assert.Contains("A list view.", prompt);
        Assert.Contains("The approved requirements.md:", prompt);
        Assert.DoesNotContain("The approved design.md:", prompt);
        Assert.Contains("keep the existing", prompt);
    }

    [Fact]
    public void UpstreamFor_ListsOnlyEarlierPhasesThatExist()
    {
        Assert.Empty(SpecPrompts.UpstreamFor(SpecPhase.Requirements, Req, Design));
        Assert.Equal(["requirements.md"], SpecPrompts.UpstreamFor(SpecPhase.Design, Req, Design).Select(u => u.FileName));
        Assert.Equal(["requirements.md", "design.md"], SpecPrompts.UpstreamFor(SpecPhase.Tasks, Req, Design).Select(u => u.FileName));
        Assert.Equal(["design.md"], SpecPrompts.UpstreamFor(SpecPhase.Tasks, null, Design).Select(u => u.FileName));
    }

    [Fact]
    public void Truncate_CutsLongDocumentsAndSaysHowMuch()
    {
        var shortText = new string('a', SpecPrompts.MaxUpstreamChars);
        var longText = new string('b', SpecPrompts.MaxUpstreamChars + 1500);

        Assert.Same(shortText, SpecPrompts.Truncate(shortText, "x.md"));
        var cut = SpecPrompts.Truncate(longText, "design.md");
        Assert.StartsWith(new string('b', SpecPrompts.MaxUpstreamChars) + "\n\n[… design.md is cut here: ", cut);
        Assert.EndsWith(" more characters aren't included.]", cut);
        Assert.Contains("is cut here", SpecPrompts.Design("todo", longText, "d.md"));
    }
}
