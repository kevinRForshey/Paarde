using Microsoft.Extensions.Logging;

using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.SpecTodo;

// Watches the open spec on disk (specs/spec-todo R7) and reports on the UI thread. Writes come in
// bursts (an editor saving, git checking out), so Changed fires once they settle; Deleted and
// Renamed fire straight away. Nothing fires after Dispose.
internal sealed class SpecFileMonitor : IDisposable
{
    private readonly ISpecFileWatcher _watcher;
    private readonly IUiDispatcher _dispatcher;
    private readonly IUiTimer _debounce;
    private readonly ILogger _logger;
    private readonly Action _changed;
    private readonly Action _deleted;
    private readonly Action<string> _renamed;
    private bool _disposed;

    public SpecFileMonitor(
        ISpecFileWatcher watcher,
        IUiDispatcher dispatcher,
        TimeSpan debounce,
        ILogger logger,
        Action changed,
        Action deleted,
        Action<string> renamed)
    {
        _watcher = watcher;
        _dispatcher = dispatcher;
        _logger = logger;
        _changed = changed;
        _deleted = deleted;
        _renamed = renamed;
        _debounce = dispatcher.CreateTimer(debounce, OnDebounceTick);
        _watcher.Changed += OnChanged;
        _watcher.Deleted += OnDeleted;
        _watcher.Renamed += OnRenamed;
    }

    // Replaces any previous watch. A file that can't be watched is logged, not reported: changes
    // to it just aren't picked up until the next Save (which still checks for conflicts).
    public void Watch(string path)
    {
        try
        {
            _watcher.Watch(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Can't watch spec {Path}; external changes won't be picked up until Save.", path);
        }
    }

    public void Stop()
    {
        _watcher.Stop();
        _debounce.Stop();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _watcher.Changed -= OnChanged;
        _watcher.Deleted -= OnDeleted;
        _watcher.Renamed -= OnRenamed;
        _watcher.Dispose();
        _debounce.Stop();
    }

    private void OnChanged() => Post(() =>
    {
        _debounce.Stop();
        _debounce.Start();
    });

    private void OnDeleted() => Post(_deleted);

    private void OnRenamed(string newPath) => Post(() => _renamed(newPath));

    private void OnDebounceTick()
    {
        _debounce.Stop();
        if (!_disposed)
        {
            _changed();
        }
    }

    // The watcher raises its events on a thread-pool thread.
    private void Post(Action action) =>
        _dispatcher.Post(() =>
        {
            if (!_disposed)
            {
                action();
            }
        });
}
