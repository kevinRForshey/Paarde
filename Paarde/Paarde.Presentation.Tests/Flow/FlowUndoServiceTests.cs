using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/ease-of-use T5 (R3.3–R3.5).
public sealed class FlowUndoServiceTests : IDisposable
{
    private readonly FakeApplyOrchestrationService _apply = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeFlowSpecSource _spec = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "paarde-undo-" + Guid.NewGuid().ToString("N"));
    private readonly FlowCoordinator _coordinator;
    private readonly FlowUndoService _sut;

    public FlowUndoServiceTests()
    {
        _workingDirectory.SetCurrent("/repo");
        _coordinator = new FlowCoordinator(new FakeNavigationService(), _workingDirectory, new FakeLocalSettingsService(), new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _sut = new FlowUndoService(_apply, _dialogs, _spec, _coordinator);
        _apply.TryUndoLastApplyResultToReturn = true;
        _apply.UndoLastApplyRevertResultToReturn = new RevertResult([new RevertFileResult("src/a.cs", true), new RevertFileResult("src/b.cs", true)]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task Undo_RestoresTheFilesAndUnticksTheTasks()
    {
        _spec.MarkedDone.Add("T2");
        _sut.Record(["src/a.cs", "src/b.cs"], _spec.OpenSpecPath);
        _sut.AddTickedTasks(["T2"]);

        var outcome = await _sut.UndoAsync();

        Assert.NotNull(outcome);
        Assert.Equal(2, outcome.Restored);
        Assert.Equal(1, outcome.Unticked);
        Assert.Equal(["T2"], _spec.MarkedOpen);
        Assert.Equal(1, _apply.TryUndoLastApplyCallCount);
        Assert.Equal("/repo", _apply.LastWorkingDirectoryPath);
        Assert.Contains("src/a.cs", _dialogs.LastConfirmMessage);
        Assert.Contains("T2", _dialogs.LastConfirmMessage);
        Assert.False(_sut.HasBatch);
    }

    [Fact]
    public async Task Undo_Declined_ChangesNothing()
    {
        _dialogs.ConfirmResultToReturn = false;
        _sut.Record(["src/a.cs"], null);

        Assert.Null(await _sut.UndoAsync());
        Assert.Equal(0, _apply.TryUndoLastApplyCallCount);
        Assert.True(_sut.HasBatch);
    }

    [Fact]
    public async Task NothingToUndo_ReturnsNullWithoutAsking()
    {
        Assert.False(_sut.HasBatch);
        Assert.Null(await _sut.UndoAsync());
        Assert.Equal(0, _dialogs.ConfirmCallCount);
    }

    [Fact]
    public void Clear_AfterACommit_LeavesNothingToUndo()
    {
        var changes = 0;
        _sut.Changed += (_, _) => changes++;
        _sut.Record(["src/a.cs"], null);

        _sut.Clear();

        Assert.False(_sut.HasBatch);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ANewerApply_ReplacesTheBatch()
    {
        _sut.Record(["src/a.cs"], null);
        _sut.AddTickedTasks(["T1"]);
        _sut.Record(["src/c.cs"], null);

        Assert.Equal(["src/c.cs"], _sut.Batch!.Files);
        Assert.Empty(_sut.Batch.TaskIds);
    }

    [Fact]
    public void ChangingProject_ClearsTheBatch()
    {
        _sut.Record(["src/a.cs"], null);

        _workingDirectory.SetCurrent("/other");

        Assert.False(_sut.HasBatch);
    }

    // A quick run's plan isn't the open spec, so its tick is undone on disk.
    [Fact]
    public async Task Undo_ASpecThatIsntOpen_UnticksOnDisk()
    {
        Directory.CreateDirectory(_folder);
        var tasks = Path.Combine(_folder, "tasks.md");
        File.WriteAllText(tasks, "- [x] T1 First\n- [ ] T2 Second\n");
        _sut.Record(["src/a.cs"], tasks);
        _sut.AddTickedTasks(["T1"]);

        var outcome = await _sut.UndoAsync();

        Assert.Equal(1, outcome!.Unticked);
        Assert.Equal("- [ ] T1 First\n- [ ] T2 Second\n", File.ReadAllText(tasks));
        Assert.Empty(_spec.MarkedOpen);
    }

    [Fact]
    public void QuickSpec_MarkOpen_IgnoresUnknownAndOpenIds()
    {
        Directory.CreateDirectory(_folder);
        var tasks = Path.Combine(_folder, "tasks.md");
        File.WriteAllText(tasks, "- [x] T1 First\n- [ ] T2 Second\n");

        Assert.Equal(0, QuickSpec.MarkOpen(tasks, ["T2", "T9"]));
        Assert.Equal(1, QuickSpec.MarkOpen(tasks, ["T1", "T1"]));
    }
}
