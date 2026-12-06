namespace Paarde.Core.Contracts.Services;

// Watches one spec file on disk (specs/spec-todo R7.1, R7.5). Events are raised on a background
// thread; consumers marshal to the UI thread themselves. A delete or rename-away followed shortly
// by the file reappearing (the atomic-replace pattern editors and SpecFileService use) is reported
// as Changed.
public interface ISpecFileWatcher : IDisposable
{
    event Action? Changed;

    event Action? Deleted;

    // The file was renamed; the argument is its new full path.
    event Action<string>? Renamed;

    // Starts watching path, replacing any previous watch.
    void Watch(string path);

    void Stop();
}
