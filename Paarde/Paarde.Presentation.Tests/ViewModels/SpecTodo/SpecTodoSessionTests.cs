using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.SpecTodo;

namespace Paarde.Presentation.Tests.ViewModels.SpecTodo;

// SpecDocumentSession, SpecFileMonitor and SpecTodoSettings: the open file, the watch on it and
// the page's remembered settings, split out of SpecTodoViewModel.
public sealed class SpecDocumentSessionTests : IDisposable
{
    private const string Text = "- [ ] Task: one\n- [ ] Task: two\n";

    private readonly string _dir = Directory.CreateTempSubdirectory("paarde-session").FullName;
    private readonly FakeSpecFileService _files = new();
    private readonly SpecDocumentSession _sut;
    private readonly string _path;

    public SpecDocumentSessionTests()
    {
        _sut = new SpecDocumentSession(_files);
        _path = Path.Combine(_dir, "tasks.md");
        File.WriteAllText(_path, Text);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Open_ReportsASwitch_OnlyForADifferentFile()
    {
        Assert.True(_sut.Open(_path, await _files.ReadAsync(_path)));
        Assert.False(_sut.Open(_path, await _files.ReadAsync(_path)));
        Assert.True(_sut.IsOpen(_path));
        Assert.Equal(Text, _sut.CurrentText);
    }

    [Fact]
    public async Task NothingOpen_HasNoTextAndNothingToWrite()
    {
        Assert.Equal(string.Empty, _sut.CurrentText);
        Assert.False(_sut.IsOpen(_path));
        Assert.Equal(SpecWriteOutcome.NothingOpen, await _sut.WriteAsync(() => Task.FromResult(true), () => false));
        Assert.False(await _sut.UndoSaveAsync());
        Assert.False(_sut.ChangedOnDisk(await _files.ReadAsync(_path)));
    }

    [Fact]
    public async Task Write_Unchanged_DoesNotTouchTheFile()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));

        Assert.Equal(SpecWriteOutcome.Unchanged, await _sut.WriteAsync(() => Task.FromResult(true), () => false));
        Assert.Equal(0, _files.WriteCount);
    }

    [Fact]
    public async Task Write_SavesEdits_AndUndoSaveRestoresTheOldText()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        CheckFirst();
        Assert.True(_sut.IsPending(_sut.CurrentText));

        Assert.Equal(SpecWriteOutcome.Written, await _sut.WriteAsync(() => Task.FromResult(true), () => false));
        Assert.StartsWith("- [x] Task: one", File.ReadAllText(_path));
        Assert.Equal(Text, _sut.UndoText);
        Assert.False(_sut.IsPending(_sut.CurrentText));

        Assert.True(await _sut.UndoSaveAsync());
        Assert.Equal(Text, File.ReadAllText(_path));
        Assert.Null(_sut.UndoText);
        Assert.Equal(Text, _sut.CurrentText);
    }

    [Fact]
    public async Task Write_KeepEdits_MovesOnlyTheSnapshot()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        var document = _sut.Document;
        CheckFirst();

        await _sut.WriteAsync(() => Task.FromResult(true), () => true);

        Assert.Same(document, _sut.Document);
        Assert.Equal(File.ReadAllText(_path), _sut.Snapshot!.Text);
    }

    [Fact]
    public async Task Write_ChangedOnDisk_AsksAndCancelsWhenRefused()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        CheckFirst();
        File.WriteAllText(_path, "changed elsewhere\n");

        Assert.Equal(SpecWriteOutcome.Cancelled, await _sut.WriteAsync(() => Task.FromResult(false), () => false));
        Assert.Equal("changed elsewhere\n", File.ReadAllText(_path));
    }

    [Fact]
    public async Task Write_ChangedOnDisk_OverwritesWhenConfirmed_AndUndoBringsBackTheirText()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        CheckFirst();
        File.WriteAllText(_path, "changed elsewhere\n");

        Assert.Equal(SpecWriteOutcome.Written, await _sut.WriteAsync(() => Task.FromResult(true), () => false));
        Assert.StartsWith("- [x] Task: one", File.ReadAllText(_path));
        Assert.Equal("changed elsewhere\n", _sut.UndoText);
    }

    [Fact]
    public async Task UndoSave_ChangedOnDisk_ThrowsAndDropsTheUndo()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        CheckFirst();
        await _sut.WriteAsync(() => Task.FromResult(true), () => false);
        File.WriteAllText(_path, "changed elsewhere\n");

        await Assert.ThrowsAsync<SpecFileConflictException>(_sut.UndoSaveAsync);
        Assert.Null(_sut.UndoText);
    }

    [Fact]
    public async Task ChangedOnDisk_OwnWriteIsNotAChange_OtherTextIs()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));

        Assert.False(_sut.ChangedOnDisk(await _files.ReadAsync(_path)));
        File.WriteAllText(_path, "changed elsewhere\n");
        Assert.True(_sut.ChangedOnDisk(await _files.ReadAsync(_path)));
    }

    [Fact]
    public async Task Open_AnotherFile_DropsTheUndo_CloseForgetsEverything()
    {
        _sut.Open(_path, await _files.ReadAsync(_path));
        CheckFirst();
        await _sut.WriteAsync(() => Task.FromResult(true), () => false);
        var other = Path.Combine(_dir, "other.md");
        File.WriteAllText(other, Text);

        _sut.Open(other, await _files.ReadAsync(other));
        Assert.Null(_sut.UndoText);

        _sut.Close();
        Assert.Null(_sut.Path);
        Assert.Null(_sut.Document);
        Assert.Null(_sut.Editor);
    }

    private void CheckFirst() => _sut.Editor!.SetChecked(_sut.Document!.AllItems().First(), true);
}

public sealed class SpecFileMonitorTests : IDisposable
{
    private readonly FakeSpecFileWatcher _watcher = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly List<string> _events = [];
    private readonly SpecFileMonitor _sut;

    public SpecFileMonitorTests() =>
        _sut = new SpecFileMonitor(
            _watcher,
            _dispatcher,
            TimeSpan.FromMilliseconds(300),
            NullLogger.Instance,
            () => _events.Add("changed"),
            () => _events.Add("deleted"),
            path => _events.Add("renamed " + path));

    private FakeUiDispatcher.FakeUiTimer Debounce => _dispatcher.CreatedTimers.Single();

    public void Dispose() => _sut.Dispose();

    [Fact]
    public void Changes_AreDebounced_AndReportedOnTheUiThread()
    {
        _sut.Watch("a.md");
        _watcher.RaiseChanged();
        _watcher.RaiseChanged();
        Assert.False(Debounce.IsRunning);

        _dispatcher.RunPending();
        Assert.True(Debounce.IsRunning);
        Assert.Empty(_events);

        Debounce.Tick();
        Assert.Equal(["changed"], _events);
        Assert.False(Debounce.IsRunning);
    }

    [Fact]
    public void DeletedAndRenamed_AreReportedStraightAway()
    {
        _watcher.RaiseDeleted();
        _watcher.RaiseRenamed("b.md");
        _dispatcher.RunPending();

        Assert.Equal(["deleted", "renamed b.md"], _events);
    }

    [Fact]
    public void Stop_EndsTheWatchAndAPendingChange()
    {
        _sut.Watch("a.md");
        _watcher.RaiseChanged();
        _dispatcher.RunPending();

        _sut.Stop();

        Assert.Null(_watcher.WatchedPath);
        Assert.False(Debounce.IsRunning);
    }

    [Fact]
    public void AfterDispose_NothingIsReported()
    {
        _watcher.RaiseDeleted();
        _sut.Dispose();
        _sut.Dispose();
        _dispatcher.RunPending();
        Debounce.Tick();

        Assert.Empty(_events);
        Assert.True(_watcher.IsDisposed);
    }
}

public sealed class SpecTodoSettingsTests
{
    private readonly FakeLocalSettingsService _local = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly List<Task> _writes = [];
    private readonly SpecTodoSettings _sut;

    public SpecTodoSettingsTests() =>
        _sut = new SpecTodoSettings(new SpecTodoWorkspaceStore(_local, NullLogger.Instance), _dispatcher, TimeSpan.FromMilliseconds(500), _writes.Add);

    private FakeUiDispatcher.FakeUiTimer Debounce => _dispatcher.CreatedTimers.Single();

    [Fact]
    public async Task SaveNow_WritesTheWorkingDirectorysState()
    {
        await _sut.SwitchToAsync("/work");
        _sut.State.AutoSave = true;

        _sut.SaveNow();
        await Task.WhenAll(_writes);

        Assert.True(_sut.IsLoaded);
        Assert.True(_local.Contains(SpecTodoSettingsKeys.Workspaces));
    }

    [Fact]
    public async Task NoWorkingDirectory_GetsAThrowawayState_AndWritesNothing()
    {
        await _sut.SwitchToAsync(" ");
        _sut.SaveNow();
        await Task.WhenAll(_writes);

        Assert.False(_local.Contains(SpecTodoSettingsKeys.Workspaces));
    }

    [Fact]
    public async Task SaveSoon_WritesOnceTheTimerFires()
    {
        await _sut.SwitchToAsync("/work");

        _sut.SaveSoon();
        Assert.True(Debounce.IsRunning);
        Assert.Empty(_writes);

        Debounce.Tick();
        await Task.WhenAll(_writes);
        _ = Assert.Single(_writes);
        Assert.False(Debounce.IsRunning);

        _sut.SaveSoon();
        _sut.Stop();
        Assert.False(Debounce.IsRunning);
    }
}
