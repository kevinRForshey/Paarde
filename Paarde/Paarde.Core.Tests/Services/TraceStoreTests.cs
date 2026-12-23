using Paarde.Core.Contracts.Services;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.Tests.TestSupport;
using Paarde.Core.ViewModels;

namespace Paarde.Core.Tests.Services;

// specs/spec-closed-loop T16 (R2.1, R2.2).
[Collection("RealProcess")]
public sealed class TraceStoreTests : IDisposable
{
    private readonly string _project = Directory.CreateTempSubdirectory("PaardeTests_Trace_").FullName;
    private readonly string _sessions = Directory.CreateTempSubdirectory("PaardeTests_Sessions_").FullName;
    private readonly string _spec;
    private readonly PromptResultStore _results = new();
    private readonly FixedTime _time = new();
    private readonly TraceStore _trace;
    private readonly List<string> _changed = [];

    public TraceStoreTests()
    {
        _spec = Directory.CreateDirectory(Path.Combine(_project, "specs", "login")).FullName;
        _trace = new TraceStore(_results, _time);
        _trace.Changed += (_, folder) => _changed.Add(folder);
    }

    public void Dispose()
    {
        TempDirectory.Delete(_project);
        TempDirectory.Delete(_sessions);
    }

    private void Target(params string[] tasks) =>
        _results.SetResult("t", [], _project, completedTasks: null, target: new BuildTarget(_spec, tasks));

    private IReadOnlyList<TraceEntry> Entries() => TraceFile.Read(_spec);

    [Fact]
    public void WithoutATargetNothingIsTraced()
    {
        _results.SetResult("t", [], _project);

        Assert.False(_trace.IsTracing);
        _trace.RecordApply([new TracedFile("a.cs", "", "x\n")]);

        Assert.False(File.Exists(TraceFile.PathIn(_spec)));
        Assert.Empty(_changed);
    }

    [Fact]
    public void RecordsAnEntryPerTaskAndFileWithLineCounts()
    {
        _results.SetResult("t", [], _project, completedTasks: ["T4", "t3"], target: new BuildTarget(_spec, ["T3"]));

        _trace.RecordApply([new TracedFile(@"src\A.cs", "a\nb\nc\n", "a\nB\nc\nd\n"), new TracedFile("src/B.cs", "", "x\n")]);

        var entries = Entries();
        Assert.Equal(["T3 src/A.cs +2 -1", "T3 src/B.cs +1 -0", "T4 src/A.cs +2 -1", "T4 src/B.cs +1 -0"],
            entries.Select(e => $"{e.TaskId} {e.Path} +{e.Added} -{e.Removed}"));
        Assert.All(entries, e => Assert.Equal(_time.GetUtcNow(), e.At));
        Assert.Single(entries.Select(e => e.ApplyId).Distinct());
        Assert.Equal([_spec], _changed);
    }

    [Fact]
    public void UndoRemovesOnlyTheLatestApply()
    {
        Target("T1");
        _trace.RecordApply([new TracedFile("a.cs", "", "1\n")]);
        Target("T2");
        _trace.RecordApply([new TracedFile("b.cs", "", "1\n")]);

        _trace.RemoveLastApply();

        Assert.Equal("T1", Assert.Single(Entries()).TaskId);
    }

    [Fact]
    public void UndoOfAnUntracedApplyLeavesTheTraceAlone()
    {
        Target("T1");
        _trace.RecordApply([new TracedFile("a.cs", "", "1\n")]);
        _results.SetResult("t", [], _project);
        _trace.RecordApply([new TracedFile("b.cs", "", "1\n")]);

        _trace.RemoveLastApply();

        Assert.Single(Entries());
    }

    // specs/code-mode T14 (R5.9): a Code-mode apply after a traced Build apply writes nothing, even
    // though the Spec result still targets T1, and Undo takes back the Code apply, not T1's.
    [Fact]
    public void CodeApply_IsUntraced_AndUndoPopsItFirst()
    {
        Target("T1");
        _trace.RecordApply([new TracedFile("a.cs", "", "1\n")]);
        var code = new UntracedTraceStore(_trace);

        code.RecordApply([new TracedFile("b.cs", "", "1\n")]);
        Assert.False(code.IsTracing);
        Assert.Equal("a.cs", Assert.Single(Entries()).Path);

        code.RemoveLastApply();
        Assert.Single(Entries());

        _trace.RemoveLastApply();
        Assert.Empty(Entries());
    }

    [Fact]
    public void RevertAllRemovesThisSessionsAppliesButKeepsEarlierOnes()
    {
        TraceFile.Write(_spec, [new TraceEntry("T9", "old.cs", 1, 0, _time.GetUtcNow(), "earlier")]);
        Target("T1");
        _trace.RecordApply([new TracedFile("a.cs", "", "1\n")]);
        _trace.RecordApply([new TracedFile("b.cs", "", "1\n")]);

        _trace.RemoveSessionApplies();
        _trace.RemoveLastApply();

        Assert.Equal("earlier", Assert.Single(Entries()).ApplyId);
    }

    [Fact]
    public void ApplyUndoAndRevertAllKeepTraceJsonInStep()
    {
        var log = new ApplyHistoryLog();
        var service = new ApplyOrchestrationService(new FileChangeApplyService(), new ApplyBackupStore(), new ApplyHistoryStore(), log,
            new GitStatusService(), new RunSessionStore(new FileService(), _results, log, _sessions), traceStore: _trace);
        Target("T1");

        service.ApplySelected([new ProposedFileChangeViewModel("src/A.cs", "one\ntwo\n", string.Empty)], _project, stageAppliedFiles: false);
        Assert.Equal("T1 src/A.cs +2", string.Join(",", Entries().Select(e => $"{e.TaskId} {e.Path} +{e.Added}")));

        Assert.True(service.TryUndoLastApply(_project, out _));
        Assert.False(File.Exists(TraceFile.PathIn(_spec)));

        service.ApplySelected([new ProposedFileChangeViewModel("src/A.cs", "one\n", string.Empty)], _project, stageAppliedFiles: false);
        Assert.Single(Entries());
        service.RevertAllApplied(_project);
        Assert.Empty(Entries());
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    }

    // specs/code-mode T19 (R9.6.3): a hand edit's files go in as manual entries and aren't on the
    // Undo stack.
    [Fact]
    public void RecordManual_WritesManualEntries_ThatUndoLeavesAlone()
    {
        _trace.RecordManual(_spec, "T6", [new ChangedFile("src/A.cs", 3, 1)]);
        _trace.RemoveLastApply();

        var entry = Assert.Single(TraceFile.Read(_spec));
        Assert.Equal(("T6", "src/A.cs", 3, 1), (entry.TaskId, entry.Path, entry.Added, entry.Removed));
        Assert.StartsWith("manual-", entry.ApplyId);
        Assert.Equal([_spec], _changed);
    }
}
