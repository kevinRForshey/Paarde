using Paarde.Core.Services;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T9: SpecFolderWatcher against the real file system.
public class SpecFolderWatcherTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;
    private readonly SpecFolderWatcher _watcher = new();

    public void Dispose()
    {
        _watcher.Dispose();
        TempDirectory.Delete(_dir);
    }

    private Task NextChange()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _watcher.Changed += () => tcs.TrySetResult();
        return tcs.Task;
    }

    [Fact]
    public async Task ReportsANewFileOnce()
    {
        var count = 0;
        _watcher.Changed += () => Interlocked.Increment(ref count);
        _watcher.Watch(_dir);
        var next = NextChange();

        File.WriteAllText(Path.Combine(_dir, "design.md"), "# D\n");
        File.AppendAllText(Path.Combine(_dir, "design.md"), "more\n");

        await next.WaitAsync(Timeout);
        await Task.Delay(SpecFolderWatcher.Debounce * 2);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ReportsDeletesAndRenames()
    {
        var path = Path.Combine(_dir, "tasks.md");
        File.WriteAllText(path, "- [ ] a\n");
        _watcher.Watch(_dir);

        var deleted = NextChange();
        File.Move(path, Path.Combine(_dir, "tasks.old"));
        await deleted.WaitAsync(Timeout);
    }

    [Fact]
    public async Task StopAndMissingFoldersRaiseNothing()
    {
        var raised = false;
        _watcher.Changed += () => raised = true;
        _watcher.Watch(Path.Combine(_dir, "missing"));
        _watcher.Watch(_dir);
        _watcher.Stop();

        File.WriteAllText(Path.Combine(_dir, "x.md"), "x");
        await Task.Delay(SpecFolderWatcher.Debounce * 3);

        Assert.False(raised);
    }
}
