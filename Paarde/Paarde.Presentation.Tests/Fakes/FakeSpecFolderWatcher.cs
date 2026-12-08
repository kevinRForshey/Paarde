using Paarde.Core.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

// Raises Changed only when a test calls RaiseChanged.
public class FakeSpecFolderWatcher : ISpecFolderWatcher
{
    public event Action? Changed;

    public string? WatchedFolder { get; private set; }

    public bool IsDisposed { get; private set; }

    public void Watch(string folderPath) => WatchedFolder = folderPath;

    public void Stop() => WatchedFolder = null;

    public void RaiseChanged() => Changed?.Invoke();

    public void Dispose() => IsDisposed = true;
}
