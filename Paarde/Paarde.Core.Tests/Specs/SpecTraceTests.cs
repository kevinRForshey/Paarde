using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T18 (R2.5, R2.8).
public sealed class SpecTraceTests
{
    private const string Requirements = """
        # Requirements

        - **R1** Sign in.
          - **R1.1** With a password.
          - **R1.2** With a passkey.
        - **R2** Sign out.
        - **R3** Remember the user.
        """;

    private const string Tasks = """
        - [x] T1 Password form _(R1.1)_
        - [ ] T2 Passkey flow _(R1.2)_
        - [x] T3 Session plumbing _(R1)_
        - [ ] T4 Sign-out button _(R2)_
        """;

    private static readonly DateTimeOffset At = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static SpecTrace Build(IReadOnlyList<TraceEntry>? entries = null, IReadOnlyList<IdMention>? mentions = null,
        IReadOnlySet<string>? changed = null)
    {
        var index = RequirementIndex.Parse(Requirements);
        var tasks = SpecParser.Parse(Tasks);
        return SpecTrace.Build(index, TraceabilityReport.Build(index, tasks), TaskIdAssigner.Assign(tasks), entries ?? [], mentions ?? [], changed);
    }

    [Fact]
    public void OneRowPerLeafWithItsCoveringTasksIncludingAParentsTasks()
    {
        var trace = Build();

        Assert.Equal(["R1.1", "R1.2", "R2", "R3"], trace.Rows.Select(r => r.Id));
        var r11 = trace.Rows[0];
        Assert.Equal("With a password.", r11.Text);
        Assert.Equal(["T1", "T3"], r11.Tasks.Select(t => t.Id));
        Assert.Equal("Password form", r11.Tasks[0].Title);
        Assert.Equal(2, r11.DoneCount);
        Assert.Equal(["T2", "T3"], trace.Rows[1].Tasks.Select(t => t.Id));
        Assert.Equal(1, trace.Rows[1].DoneCount);
        Assert.Empty(trace.Rows[3].Tasks);
    }

    [Fact]
    public void FilesComeFromTheCoveringTasksEntriesSummedPerPath()
    {
        var trace = Build(entries:
        [
            new("T1", "src/Login.cs", 10, 2, At, "a"),
            new("T1", "src/Login.cs", 3, 1, At.AddMinutes(5), "b"),
            new("T3", "src/Login.cs", 1, 0, At, "c"),
            new("T3", "src/Session.cs", 4, 0, At, "c"),
            new("T4", "src/Logout.cs", 2, 0, At, "d"),
        ]);

        var files = trace.Rows[0].Files;
        Assert.Equal(["src/Login.cs", "src/Session.cs"], files.Select(f => f.Path));
        Assert.Equal((14, 3), (files[0].Added, files[0].Removed));
        Assert.Equal(["T1", "T3"], files[0].TaskIds);
        Assert.Equal(At.AddMinutes(5), files[0].LastAt);
        Assert.Equal(["src/Logout.cs"], trace.Rows[2].Files.Select(f => f.Path));
        Assert.Empty(trace.Rows[3].Files);
    }

    [Fact]
    public void MentionsOfTheRequirementItsRelativesAndItsTasksAreTraced()
    {
        var trace = Build(mentions:
        [
            new("R1.1", "src/Login.cs", 4, false),
            new("R1", "README.md", 1, false),
            new("T1", "Login.Tests/LoginTests.cs", 9, true),
            new("R1.2", "src/Passkey.cs", 2, false),
            new("R1.1.1", "src/Hash.cs", 7, false),
            new("R10", "src/Other.cs", 1, false),
        ]);

        Assert.Equal(["Login.Tests/LoginTests.cs:9", "README.md:1", "src/Hash.cs:7", "src/Login.cs:4"],
            trace.Rows[0].Mentions.Select(m => $"{m.Path}:{m.Line}"));
        Assert.Equal(["Login.Tests/LoginTests.cs"], trace.Rows[0].TestMentions.Select(m => m.Path));
        Assert.Equal(3, trace.Rows[0].CodeMentions.Count);
        Assert.True(trace.Rows[0].HasTests);
        Assert.Equal(["README.md", "src/Passkey.cs"], trace.Rows[1].Mentions.Select(m => m.Path));
        Assert.False(trace.Rows[1].HasTests);
        Assert.Empty(trace.Rows[3].Mentions);
    }

    [Fact]
    public void FiltersPickRowsWithNoTasksNoTestsOrAChangedRequirement()
    {
        var trace = Build(mentions: [new("R1.1", "LoginTests.cs", 1, true)], changed: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "R1" });

        Assert.Equal(4, trace.CountOf(TraceFilter.All));
        Assert.Equal(["R3"], trace.Filter(TraceFilter.NoTasks).Select(r => r.Id));
        Assert.Equal(["R1.2", "R2", "R3"], trace.Filter(TraceFilter.NoTests).Select(r => r.Id));
        Assert.Equal(["R1.1", "R1.2"], trace.Filter(TraceFilter.Changed).Select(r => r.Id));
    }

    [Fact]
    public void NoRequirementsMeansNoRows()
    {
        var tasks = SpecParser.Parse(Tasks);
        var trace = SpecTrace.Build(RequirementIndex.Empty, TraceabilityReport.Build(RequirementIndex.Empty, tasks), TaskIdAssigner.Assign(tasks), [], []);

        Assert.Empty(trace.Rows);
        Assert.Empty(SpecTrace.Empty.Rows);
    }
}
