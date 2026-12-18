using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T6, T7, T8.
public class TraceabilityTests
{
    private const string Requirements = """
        # Requirements

        R9 mentioned in prose is not a definition.

        ### R1 — Spec folders

        - **R1.1** A spec is a folder.
        - **R1.2** Discovery groups files.

        ### R2 — Gates

        - R2.1 Status.
        - R2.2 Approval.
        - [ ] R2.3 Written as a checkbox.

        ## Non-functional

        - **NFR-1** Fast.

        ## Acceptance criteria

        - **AC-1** It works.

        ```
        ### R7 — inside a fence
        ```

        **R3** A bold paragraph requirement.
        """;

    [Fact]
    public void IndexFindsDefinitionsInOrder()
    {
        var index = RequirementIndex.Parse(Requirements);

        Assert.Equal(["R1", "R1.1", "R1.2", "R2", "R2.1", "R2.2", "R2.3", "NFR-1", "AC-1", "R3"], index.Ids);
        Assert.Equal(["R1.1", "R1.2", "R2.1", "R2.2", "R2.3", "R3"], index.Leaves);
        Assert.False(index.IsDefined("R9"));
        Assert.False(index.IsDefined("R7"));
    }

    // specs/spec-closed-loop T1.
    [Fact]
    public void IndexRecordsOneBasedDefinitionLines()
    {
        var index = RequirementIndex.Parse(Requirements);

        Assert.Equal(5, index.LineOf("R1"));
        Assert.Equal(7, index.LineOf("R1.1"));
        Assert.Equal(8, index.LineOf("r1.2"));
        Assert.Equal(0, index.LineOf("R7"));
        Assert.Equal(0, index.LineOf("R9"));
    }

    // specs/spec-closed-loop T1: duplicates stay out of Ids but are kept in Definitions.
    [Fact]
    public void DefinitionsKeepDuplicatesInOrder()
    {
        var index = RequirementIndex.Parse("""
            ### R2 — First

            - **R2.1** One.

            ### R2 — Again
            """);

        Assert.Equal(["R2", "R2.1"], index.Ids);
        Assert.Equal(
            [new RequirementDefinition("R2", 1, "First"), new RequirementDefinition("R2.1", 3, "One."), new RequirementDefinition("R2", 5, "Again")],
            index.Definitions);
        Assert.Equal(1, index.LineOf("R2"));
        Assert.Equal("First", index.TextOf("R2"));
    }

    [Fact]
    public void ParentsOfDefinedIdsAreKnown()
    {
        var index = RequirementIndex.Parse("- **R4.1** child only\n");

        Assert.True(index.IsKnown("R4"));
        Assert.False(index.IsDefined("R4"));
        Assert.Equal("R4.1", RequirementIndex.ParentOf("R4.1.2"));
        Assert.Null(RequirementIndex.ParentOf("AC-1"));
        Assert.Null(RequirementIndex.ParentOf("R4"));
    }

    [Fact]
    public void ReportCountsCoverageThroughParentsAndFlagsUnknowns()
    {
        var index = RequirementIndex.Parse(Requirements);
        var tasks = SpecParser.Parse("""
            # Tasks
            - [ ] T1 Folders _(R1)_
            - [ ] T2 Status
                  and approval _(R2.1, R2.2, AC-1)_
            - [ ] T3 Typo (R8.4)
            - [ ] T4 No references
            """);

        var report = TraceabilityReport.Build(index, tasks);

        Assert.Equal(["R1.1", "R1.2", "R2.1", "R2.2"], report.Covered);
        Assert.Equal(["R2.3", "R3"], report.Uncovered);
        Assert.Equal(6, report.RequirementCount);
        var unknown = Assert.Single(report.UnknownReferences);
        Assert.Equal("R8.4", unknown.Reference);
        Assert.Equal("T3 Typo (R8.4)", unknown.Task.Title);
        Assert.True(report.HasGaps);

        var t2 = tasks.AllItems().Single(i => i.Title.StartsWith("T2"));
        Assert.Equal(["R2.1", "R2.2", "AC-1"], report.ReferencesOf(t2));
        Assert.Empty(report.ReferencesOf(tasks.AllItems().Single(i => i.Title.StartsWith("T4"))));
    }

    [Fact]
    public void FullCoverageHasNoGaps()
    {
        var index = RequirementIndex.Parse("### R1 — a\n- **R1.1** x\n- **NFR-2** y\n");
        var report = TraceabilityReport.Build(index, SpecParser.Parse("- [ ] T1 _(R1.1)_\n"));

        Assert.False(report.HasGaps);
        Assert.Equal(1, report.RequirementCount);
    }

    [Theory]
    [InlineData("Do it _(R1.2, R3)_", new[] { "R1.2", "R3" })]
    [InlineData("Do it [R2.1]", new[] { "R2.1" })]
    [InlineData("Do it (r2.1).", new[] { "R2.1" })]
    [InlineData("Ranges _(R2.3–R2.5, AC-1-AC-3)_", new[] { "R2.3", "R2.4", "R2.5", "AC-1", "AC-2", "AC-3" })]
    [InlineData("Odd range _(R1.2–R3)_", new[] { "R1.2", "R3" })]
    [InlineData("Backwards _(R5–R2)_", new[] { "R5", "R2" })]
    [InlineData("Mentions R4 in the title (see notes)", new[] { "R4" })]
    [InlineData("NFR-1 and R1.1", new[] { "NFR-1", "R1.1" })]
    [InlineData("REST and ARR2 and R1x", new string[0])]
    public void ExtractsReferencesFromATask(string title, string[] expected)
    {
        var item = Assert.Single(SpecParser.Parse($"- [ ] {title}\n").AllItems());

        Assert.Equal(expected, TraceabilityReport.ExtractReferences(item));
    }

    [Fact]
    public void GroupFollowedByNotesStillCounts()
    {
        var item = Assert.Single(SpecParser.Parse("- [x] T1 Add DTO.\n  more _(R2.1, R2.2)_ — done 2026-10-23, see R9.\n").AllItems());

        Assert.Equal(["R2.1", "R2.2"], TraceabilityReport.ExtractReferences(item));
    }

    [Fact]
    public void CitingAChildOfAnUnlabelledRequirementCoversIt()
    {
        var index = RequirementIndex.Parse("### R1 — Trigger\n1. THE SYSTEM SHALL x\n### R2 — Other\n");
        var report = TraceabilityReport.Build(index, SpecParser.Parse("- [ ] T1 _(R1.1)_\n"));

        Assert.True(index.IsKnown("R1.1"));
        Assert.False(index.IsKnown("R3.1"));
        Assert.Equal(["R1"], report.Covered);
        Assert.Equal(["R2"], report.Uncovered);
        Assert.Empty(report.UnknownReferences);
    }

    [Fact]
    public void NotesBelowATaskAreNotContinuation()
    {
        var item = SpecParser.Parse("- [ ] T1 Title\n  - note (R5)\n").AllItems().First();

        Assert.Empty(TraceabilityReport.ExtractReferences(item));
    }

    [Fact]
    public void AssignsLeadingIdsAndPositionFallbacks()
    {
        var doc = SpecParser.Parse("""
            # Tasks
            - [x] T1 Done
            - [ ] **T2** Bold id
            - [ ] Untitled task
            - [ ] T2 Duplicate id
            - [ ] Parent
              - [ ] 3.1 Child
              - [ ] W1: Windows
            - [ ] T10a Suffix
            - [ ] TODO not an id
            """);

        var ids = TaskIdAssigner.Assign(doc);

        Assert.Equal(["T1", "T2", "#3", "#4", "3.1", "W1", "T10a", "#8"], ids.All.Select(t => t.Id));
        Assert.Equal(["T2", "#3", "#4", "3.1", "W1", "T10a", "#8"], ids.Open.Select(t => t.Id));
        Assert.Equal("Untitled task", ids.Find("#3")?.Title);
        Assert.Equal("Untitled task", ids.Find("3")?.Title);
        Assert.Equal("**T2** Bold id", ids.Find(" **t2** ")?.Title);
        Assert.Equal("T1 Done", ids.Find("T1")?.Title);
        Assert.Null(ids.Find("T99"));
        Assert.Null(ids.Find("  "));
        Assert.Null(ids.Find("Parent"));
        Assert.Equal("W1", ids.IdOf(ids.Find("W1")!));
        Assert.Null(ids.IdOf(doc.AllItems().Single(i => i.Title == "Parent")));
    }

    [Theory]
    [InlineData(SpecPhase.Requirements)]
    [InlineData(SpecPhase.Design)]
    [InlineData(SpecPhase.Tasks)]
    public void TemplatesNameTheSpec(SpecPhase phase) => Assert.Contains("todo-cli", SpecTemplates.For(phase, "todo-cli"));

    [Fact]
    public void TasksTemplateGuidanceIsNotParsedAsTasks()
    {
        var doc = SpecParser.Parse(SpecTemplates.Tasks("x"));

        Assert.Empty(TaskIdAssigner.LeafTasks(doc));
    }

    [Fact]
    public void RequirementsTemplateDefinesAStarterRequirement()
    {
        var index = RequirementIndex.Parse(SpecTemplates.Requirements("x"));

        Assert.Equal(["R1", "R1.1"], index.Ids);
        Assert.Throws<ArgumentOutOfRangeException>(() => SpecTemplates.For((SpecPhase)9, "x"));
    }
}
