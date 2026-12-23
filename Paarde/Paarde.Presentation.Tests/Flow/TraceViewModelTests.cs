using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/spec-closed-loop T19 (R2.7, R2.9, NFR-5).
public sealed class TraceViewModelTests : IDisposable
{
    private const string Requirements = "# Requirements\n- **R1** Sign in.\n  - **R1.1** Password.\n  - **R1.2** Passkey.\n- **R2** Sign out.\n";
    private const string Tasks = "# Tasks\n- [x] T1 Form _(R1.1)_\n- [ ] T2 Passkey _(R1.2)_\n- [ ] Unnamed _(R2)_\n";

    private readonly string _root = Directory.CreateTempSubdirectory("paarde-trace-").FullName;
    private readonly FakeMentionIndex _index = new();
    private readonly FakeTraceStore _store = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly RecordingDocuments _documents = new();
    private readonly TraceViewModel _trace;
    private SpecWorkspaceViewModel? _workspace;

    public TraceViewModelTests()
    {
        Directory.CreateDirectory(SpecFolderPath);
        _trace = new TraceViewModel(_index, _store, _dispatcher, _documents);
    }

    public void Dispose()
    {
        _workspace?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string SpecFolderPath => Path.Combine(_root, "specs", "login");

    private SpecFolder Spec => SpecFolder.ForFolder(SpecFolderPath);

    private SpecWorkspaceViewModel Open(string? requirements = Requirements, string? tasks = Tasks)
    {
        if (requirements is not null)
        {
            File.WriteAllText(Spec.PathFor(SpecPhase.Requirements)!, requirements);
        }

        if (tasks is not null)
        {
            File.WriteAllText(Spec.PathFor(SpecPhase.Tasks)!, tasks);
        }

        _workspace = new SpecWorkspaceViewModel(Spec, new FakeDialogService(), _dispatcher);
        _trace.Attach(_workspace, _root);
        return _workspace;
    }

    [Fact]
    public void AttachingBuildsOneRowPerLeafAndScansForTheSpecsIds()
    {
        Open();

        Assert.True(_trace.HasTable);
        Assert.Null(_trace.EmptyText);
        Assert.Equal(["R1.1", "R1.2", "R2"], _trace.Rows.Select(r => r.Id));
        Assert.Equal("1 / 1", _trace.Rows[0].TasksText);
        Assert.Equal("No tests", _trace.Rows[0].TestsText);
        Assert.Equal("3 of 3 requirements have tasks · 0 of 3 have tests", _trace.Summary);
        Assert.Equal((_root, SpecFolderPath), (_index.LastRoot, _index.LastSpecFolder));
        Assert.Equal(["R1", "R1.1", "R1.2", "R2", "T1", "T2"], _index.LastIds!.Order(StringComparer.Ordinal));
        Assert.True(_trace.IsScanning);
    }

    [Fact]
    public void AFinishedScanAndATraceChangeRebuildTheRows()
    {
        Open();
        _index.Complete([new IdMention("R1.1", "Login.Tests/LoginTests.cs", 3, true)]);
        _dispatcher.RunPending();

        Assert.False(_trace.IsScanning);
        Assert.Equal("1 test", _trace.Rows[0].TestsText);
        Assert.Equal("3 of 3 requirements have tasks · 1 of 3 have tests", _trace.Summary);

        TraceFile.Write(SpecFolderPath, [new TraceEntry("T1", "src/Login.cs", 5, 1, DateTimeOffset.UnixEpoch, "a")]);
        _store.Raise(Path.Combine(_root, "specs", "other"));
        _dispatcher.RunPending();
        Assert.Empty(_trace.Rows[0].Files);

        _store.Raise(SpecFolderPath);
        _dispatcher.RunPending();
        var file = Assert.Single(_trace.Rows[0].Files);
        Assert.Equal("+5 −1 · T1", file.Detail);
    }

    [Fact]
    public void FiltersShowTheirCountsAndKeepExpandedRowsOpen()
    {
        Open();
        _trace.Rows[1].IsExpanded = true;

        Assert.Equal(["All (3)", "No tasks (0)", "No tests (3)", "Changed (0)"], _trace.Filters.Select(f => f.Label));
        _trace.Filters[2].IsSelected = true;

        Assert.Equal(TraceFilter.NoTests, _trace.Filter);
        Assert.True(_trace.Filters[2].IsSelected);
        Assert.False(_trace.Filters[0].IsSelected);
        Assert.True(_trace.Rows[1].IsExpanded);

        _trace.Filter = TraceFilter.Changed;
        Assert.Empty(_trace.Rows);
        Assert.True(_trace.HasNoFilteredRows);
    }

    [Fact]
    public void OpenLocationOpensTheFileAtItsLine()
    {
        Open();

        _trace.OpenLocationCommand.Execute(new TraceLocation("src/Login.cs", 12, "src/Login.cs:12", "R1.1", false));
        _trace.OpenLocationCommand.Execute(new TraceLocation("src/Session.cs", 0, "src/Session.cs", "", false));

        Assert.Equal([(Path.Combine(_root, "src/Login.cs"), new LspPosition(11, 0)), (Path.Combine(_root, "src/Session.cs"), (LspPosition?)null)],
            _documents.Opened);
    }

    [Fact]
    public void RequirementsWithoutIdsShowTheExplanationAndDoNotScan() // R2.9, AC-10
    {
        Open(requirements: "# Requirements\n\nUsers sign in.\n", tasks: null);

        Assert.Equal(TraceViewModel.NoIdsText, _trace.EmptyText);
        Assert.False(_trace.HasTable);
        Assert.Empty(_trace.Rows);
        Assert.Null(_index.LastIds);
        Assert.False(_trace.RescanCommand.CanExecute(null));
    }

    [Fact]
    public void ASingleDocumentSpecExplainsWhyThereIsNoTrace() // NFR-5
    {
        var path = Path.Combine(_root, "ROADMAP.md");
        File.WriteAllText(path, "- [ ] Do things\n");
        _workspace = new SpecWorkspaceViewModel(SpecFolder.ForDocument("ROADMAP.md", path), new FakeDialogService(), _dispatcher);

        _trace.Attach(_workspace, _root);

        Assert.Equal(TraceViewModel.SingleDocumentText, _trace.EmptyText);
    }

    [Fact]
    public void OpeningTheTestStepRescansOnce() // R2.6
    {
        Open();
        _index.Complete([]);
        _dispatcher.RunPending();
        _index.ScanCount = 0;

        _trace.OnStepShown(FlowStep.Test);
        _index.Complete([]);
        _dispatcher.RunPending();
        _trace.OnStepShown(FlowStep.Test);
        _trace.OnStepShown(FlowStep.Git);

        Assert.Equal(1, _index.ScanCount);
    }

    [Fact]
    public void DetachingClearsTheRowsAndCancelsTheScan()
    {
        Open();

        _trace.Attach(null, null);

        Assert.Empty(_trace.Rows);
        Assert.Equal(TraceViewModel.NoIdsText, _trace.EmptyText);
        Assert.True(_index.Cancelled > 0);
    }

    // ScanAsync's task never completes, so no continuation runs on the thread pool; the view model
    // learns a scan finished from ScanCompleted, as it does from the real index.
    internal sealed class FakeMentionIndex : IIdMentionIndex
    {
        public IReadOnlyList<IdMention> Mentions { get; private set; } = [];

        public bool IsScanning { get; private set; }

        public string? LastRoot { get; private set; }

        public string? LastSpecFolder { get; private set; }

        public IReadOnlySet<string>? LastIds { get; private set; }

        public int ScanCount { get; set; }

        public int Cancelled { get; private set; }

        public event EventHandler? ScanCompleted;

        public Task ScanAsync(string projectRoot, string specFolderPath, IReadOnlySet<string> ids, CancellationToken cancellationToken = default)
        {
            (LastRoot, LastSpecFolder, LastIds) = (projectRoot, specFolderPath, ids);
            ScanCount++;
            IsScanning = true;
            return new TaskCompletionSource().Task;
        }

        public void Cancel() => Cancelled++;

        public void Complete(IReadOnlyList<IdMention> mentions)
        {
            Mentions = mentions;
            IsScanning = false;
            ScanCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    internal sealed class FakeTraceStore : ITraceStore
    {
        public bool IsTracing => false;

        public event EventHandler<string>? Changed;

        public void RecordApply(IReadOnlyList<TracedFile> files)
        {
        }

        public void RecordUntracedApply()
        {
        }

        public void RecordManual(string specFolder, string taskId, IReadOnlyList<ChangedFile> files)
        {
        }

        public void RemoveLastApply()
        {
        }

        public void RemoveSessionApplies()
        {
        }

        public void Raise(string folder) => Changed?.Invoke(this, folder);
    }

    private sealed class RecordingDocuments : IWorkbenchDocuments
    {
        public List<(string, LspPosition?)> Opened { get; } = [];

        public void OpenToolPage(Type pageViewModel, object? parameter = null)
        {
        }

        public void OpenFile(string filePath, LspPosition? position = null) => Opened.Add((filePath, position));

        public void SelectStep()
        {
        }
    }
}
