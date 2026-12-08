using Paarde.Core.Contracts.Services;

namespace Paarde.Core.Services;

// specs/sdd-workflow T9: a FileSystemWatcher on one spec folder (not its subfolders), debounced so
// an editor's save-via-temp-file burst raises Changed once.
public sealed class SpecFolderWatcher : ISpecFolderWatcher
{
    internal static TimeSpan Debounce { get; set; } = TimeSpan.FromMilliseconds(300);

    private readonly object _gate = new();
    private FileSystemWatcher? _watcher;
    private Timer? _timer;
    private int _generation;

    public event Action? Changed;

    public void Watch(string folderPath)
    {
        lock (_gate)
        {
            StopCore();
            if (!Directory.Exists(folderPath))
            {
                return;
            }

            var generation = ++_generation;
            var watcher = new FileSystemWatcher(folderPath)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
            };
            FileSystemEventHandler onEvent = (_, _) => Schedule(generation);
            watcher.Changed += onEvent;
            watcher.Created += onEvent;
            watcher.Deleted += onEvent;
            watcher.Renamed += (_, _) => Schedule(generation);
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            StopCore();
        }
    }

    public void Dispose() => Stop();

    private void Schedule(int generation)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            _timer?.Dispose();
            _timer = new Timer(_ => Fire(generation), null, Debounce, Timeout.InfiniteTimeSpan);
        }
    }

    private void Fire(int generation)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }
        }

        Changed?.Invoke();
    }

    private void StopCore()
    {
        _generation++;
        _watcher?.Dispose();
        _watcher = null;
        _timer?.Dispose();
        _timer = null;
    }
}
