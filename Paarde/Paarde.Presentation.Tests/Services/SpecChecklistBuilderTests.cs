using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.Services;

public class SpecChecklistBuilderTests
{
    // The tasks.md the Avalonia render test writes for its demo project.
    private const string Tasks = "- [ ] T1 Add item command _(R1.1)_\n- [ ] T2 List items\n  - [ ] T2.1 Show done marker\n- [x] T3 Project skeleton\n";

    private const string Requirements = "# Requirements\n\n- **R1** Items\n  - **R1.1** Add an item.\n";

    // specs/ease-of-use R9.2: the reference shows as a chip, so the title drops the raw suffix.
    [Fact]
    public void Build_WithReport_StripsTheReferenceSuffixAndKeepsTheId()
    {
        var document = SpecParser.Parse(Tasks);
        var report = TraceabilityReport.Build(RequirementIndex.Parse(Requirements), document);

        var rows = SpecChecklistBuilder.Build(document, report: report);

        var first = rows[0];
        Assert.Equal("T1 Add item command", first.Title);
        Assert.Equal(["R1.1"], first.References);
        Assert.Equal("T2 List items", rows[1].Title);
    }

    // specs/code-mode T21 (R9.1): leaf tasks carry their ID for Edit code by hand; only open ones offer it.
    [Fact]
    public void Build_GivesLeafTasksTheirIds_AndOnlyOpenOnesCanBeEditedByHand()
    {
        var rows = SpecChecklistBuilder.Build(SpecParser.Parse(Tasks));

        Assert.Equal("T1", rows[0].TaskId);
        Assert.True(rows[0].CanEditByHand);
        Assert.Null(rows[1].TaskId); // T2 has a subtask
        Assert.Equal("T2.1", rows[2].TaskId);
        Assert.Equal("T3", rows[3].TaskId);
        Assert.False(rows[3].CanEditByHand); // done
    }

    [Fact]
    public void Build_WithoutReport_KeepsTheTitleAsWritten()
    {
        var rows = SpecChecklistBuilder.Build(SpecParser.Parse(Tasks));

        Assert.Equal("T1 Add item command _(R1.1)_", rows[0].Title);
    }

    [Theory]
    [InlineData("T1 Add item _(R1.1)_", "T1 Add item")]
    [InlineData("T1 Add item (R1, R2.3).", "T1 Add item")]
    [InlineData("_(R1.1)_", "_(R1.1)_")]
    [InlineData("T4 Plain", "T4 Plain")]
    public void WithoutReferences(string title, string expected) =>
        Assert.Equal(expected, SpecBuildContext.WithoutReferences(title));
}
