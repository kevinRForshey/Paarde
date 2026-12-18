using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T8 (R3.2, R3.3).
public class RequirementDiffTests
{
    private const string Approved = """
        ### R1 — List

        - **R1.1** Show the rows.
        - **R1.2** Sort the rows by name
          when the header is clicked.

        ### R2 — Export

        - **R2.1** Export to CSV.
        """;

    private static IReadOnlyList<RequirementChange> Diff(string before, string after)
    {
        var old = RequirementIndex.Parse(before);
        return RequirementDiff.Compare(RequirementHashes.Compute(old), RequirementHashes.Texts(old), RequirementIndex.Parse(after));
    }

    [Fact]
    public void UnchangedDocumentHasNoChanges() => Assert.Empty(Diff(Approved, Approved));

    [Fact]
    public void RewrappingIsNotAChange() =>
        Assert.Empty(Diff(Approved, Approved.Replace("by name\n  when the header", "by name when\n  the header")));

    [Fact]
    public void FullTextIncludesWrappedLines() =>
        Assert.Equal("Sort the rows by name when the header is clicked.", RequirementIndex.Parse(Approved).FullTextOf("R1.2"));

    [Fact]
    public void ChangeAddAndRemoveAreReportedWithTheirTexts()
    {
        var after = Approved
            .Replace("Show the rows.", "Show the rows, ten at a time.")
            .Replace("- **R2.1** Export to CSV.", "- **R2.2** Export to JSON.");

        var changes = Diff(Approved, after);

        Assert.Equal(
            [
                new RequirementChange("R1.1", RequirementChangeKind.Changed, "Show the rows.", "Show the rows, ten at a time."),
                new RequirementChange("R2.2", RequirementChangeKind.Added, null, "Export to JSON."),
                new RequirementChange("R2.1", RequirementChangeKind.Removed, "Export to CSV.", null),
            ],
            changes);
    }

    [Fact]
    public void ParentTextChangeChangesOnlyTheParent()
    {
        var changes = Diff(Approved, Approved.Replace("### R1 — List", "### R1 — The list"));

        var change = Assert.Single(changes);
        Assert.Equal(("R1", RequirementChangeKind.Changed), (change.Id, change.Kind));
    }

    [Fact]
    public void MissingRecordedTextsLeaveOldTextNull()
    {
        var old = RequirementIndex.Parse(Approved);
        var changes = RequirementDiff.Compare(RequirementHashes.Compute(old), null,
            RequirementIndex.Parse(Approved.Replace("Export to CSV.", "Export to TSV.")));

        Assert.Null(Assert.Single(changes).OldText);
    }

    [Fact]
    public void DoneTasksReferringToAChangeItsParentOrChildAreAffected()
    {
        var tasks = SpecParser.Parse("""
            - [x] T1 Rows _(R1.1)_
            - [x] T2 The whole list _(R1)_
            - [ ] T3 Open, so not affected _(R1.1)_
            - [x] T4 Export _(R2.1)_
            - [x] T5 Child of a parent change _(R2.1)_
            """);
        var current = RequirementIndex.Parse(Approved.Replace("Show the rows.", "Show the rows, paged."));
        var report = TraceabilityReport.Build(current, tasks);

        var affected = RequirementDiff.AffectedTasks(Diff(Approved, Approved.Replace("Show the rows.", "Show the rows, paged.")), report);

        Assert.Equal(["T1 Rows", "T2 The whole list"], affected.Select(a => a.Task.Title.Split(" _(")[0]));
        Assert.All(affected, a => Assert.Equal(["R1.1"], a.ChangedIds));

        var parentChange = Diff(Approved, Approved.Replace("### R2 — Export", "### R2 — Exporting"));
        var byParent = RequirementDiff.AffectedTasks(parentChange, TraceabilityReport.Build(current, tasks));
        Assert.Equal(["T4 Export", "T5 Child of a parent change"], byParent.Select(a => a.Task.Title.Split(" _(")[0]));
    }

    [Fact]
    public void AddedRequirementsAffectNothing()
    {
        var tasks = SpecParser.Parse("- [x] T1 Rows _(R1)_\n");
        var after = Approved + "\n- **R1.3** Filter the rows.\n";
        var report = TraceabilityReport.Build(RequirementIndex.Parse(after), tasks);

        Assert.Empty(RequirementDiff.AffectedTasks(Diff(Approved, after), report));
    }

    // ---- T10 (R3.7) ----

    [Fact]
    public void ReopenedNoteNamesChangedThenRemovedIds()
    {
        var date = new DateOnly(2026, 12, 17);
        RequirementChange Change(string id, RequirementChangeKind kind) => new(id, kind, null, null);

        Assert.Equal("_2026-12-17: Reopened — R2.3 changed._", RequirementDiff.ReopenedNote(date, [Change("R2.3", RequirementChangeKind.Changed)]));
        Assert.Equal("_2026-12-17: Reopened — R1.1, R1.2 and R1.3 changed; R2.1 removed._", RequirementDiff.ReopenedNote(date,
        [
            Change("R1.1", RequirementChangeKind.Changed), Change("R2.1", RequirementChangeKind.Removed),
            Change("R1.2", RequirementChangeKind.Changed), Change("R1.3", RequirementChangeKind.Changed),
        ]));
    }

    [Theory]
    [InlineData(
        "- [x] T1 Rows _(R1.1)_\n- [ ] T2 Next\n",
        "- [x] T1 Rows _(R1.1)_\n  _note_\n- [ ] T2 Next\n")]
    [InlineData( // after the notes it already has, before the blank line
        "- [x] T1 Rows _(R1.1)_\n  _2026-12-01: Done._\n\n## Next\n",
        "- [x] T1 Rows _(R1.1)_\n  _2026-12-01: Done._\n  _note_\n\n## Next\n")]
    [InlineData( // before its subtasks, indented under a nested numbered item
        "- [ ] Phase\n  1. [x] T1 Rows\n     - [x] T1.1 Part\n",
        "- [ ] Phase\n  1. [x] T1 Rows\n     _note_\n     - [x] T1.1 Part\n")]
    [InlineData(
        "- [x] T1 Rows\r\n- [ ] T2\r\n",
        "- [x] T1 Rows\r\n  _note_\r\n- [ ] T2\r\n")]
    public void AddNotePutsTheNoteUnderTheTaskAndReparsesTheSame(string before, string expected)
    {
        var doc = SpecParser.Parse(before);
        var task = doc.AllItems().First(i => i.Title.StartsWith("T1 Rows", StringComparison.Ordinal));

        new SpecEditor(doc).AddNote(task, "_note_");

        var text = SpecSerializer.Serialize(doc);
        Assert.Equal(expected, text);
        var reparsed = SpecParser.Parse(text).AllItems().First(i => i.Title.StartsWith("T1 Rows", StringComparison.Ordinal));
        Assert.Contains(reparsed.Children, c => c is TextLine line && line.Text.Trim() == "_note_");
        Assert.Equal(doc.AllItems().Count(), SpecParser.Parse(text).AllItems().Count());
    }
}
