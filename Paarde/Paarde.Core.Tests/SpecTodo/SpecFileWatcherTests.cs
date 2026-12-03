using Paarde.Core.Contracts.Services;
using Paarde.Core.Services;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.SpecTodo;

// specs/spec-todo T8: SpecFileWatcher against the real file system.
public class SpecFileWatcherTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;
    private readonly SpecFileWatcher _watcher = new();
    private readonly string _path;

    public SpecFileWatcherTests()
    {
        _path = Path.Combine(_dir, "spec.md");
        File.WriteAllText(_path, "- [ ] a\n");
    }

    public void Dispose()
    {
        _watcher.Dispose();
        TempDirectory.Delete(_dir);
    }

    private Task<string> NextEvent()
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _watcher.Changed += () => tcs.TrySetResult("changed");
        _watcher.Deleted += () => tcs.TrySetResult("deleted");
        _watcher.Renamed += p => tcs.TrySetResult("renamed:" + Path.GetFileName(p));
        return tcs.Task;
    }

    [Fact]
    public async Task ReportsInPlaceEdits()
    {
        var next = NextEvent();
        _watcher.Watch(_path);
        await File.WriteAllTextAsync(_path, "- [x] a\n");
        Assert.Equal("changed", await next.WaitAsync(Timeout));
    }

    [Fact]
    public async Task ReportsAtomicReplaceAsChanged()
    {
        var next = NextEvent();
        _watcher.Watch(_path);
        var snapshot = await new SpecFileService().ReadAsync(_path);
        await new SpecFileService().WriteAsync(snapshot, "- [x] a\n");
        Assert.Equal("changed", await next.WaitAsync(Timeout));
    }

    [Fact]
    public async Task ReportsDeletion()
    {
        var deleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _watcher.Deleted += () => deleted.TrySetResult();
        _watcher.Watch(_path);
        File.Delete(_path);
        await deleted.Task.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ReportsRenameAway()
    {
        var renamed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _watcher.Renamed += p => renamed.TrySetResult(p);
        _watcher.Watch(_path);
        File.Move(_path, Path.Combine(_dir, "other.md"));
        Assert.Equal("other.md", Path.GetFileName(await renamed.Task.WaitAsync(Timeout)));
    }

    [Fact]
    public async Task IgnoresOtherFilesAndStops()
    {
        var fired = false;
        _watcher.Changed += () => fired = true;
        _watcher.Deleted += () => fired = true;
        _watcher.Watch(_path);
        await File.WriteAllTextAsync(Path.Combine(_dir, "other.md"), "x");
        _watcher.Stop();
        await File.WriteAllTextAsync(_path, "changed");
        await Task.Delay(500);
        Assert.False(fired);
    }
}
