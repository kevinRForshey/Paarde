using Paarde.Core.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

// Raises its events only when a test calls the Raise* methods.
public class FakeSpecFileWatcher : ISpecFileWatcher
{
    public event Action? Changed;

    public event Action? Deleted;

    public event Action<string>? Renamed;

    public string? WatchedPath { get; private set; }

    public bool IsDisposed { get; private set; }

    public void Watch(string path) => WatchedPath = path;

    public void Stop() => WatchedPath = null;

    public void RaiseChanged() => Changed?.Invoke();

    public void RaiseDeleted() => Deleted?.Invoke();

    public void RaiseRenamed(string newPath) => Renamed?.Invoke(newPath);

    public void Dispose() => IsDisposed = true;
}
