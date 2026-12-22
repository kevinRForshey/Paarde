using Paarde.Core.Contracts.Services;

namespace Paarde.Core.Services;

// specs/spec-todo R7.1, R7.5: a FileSystemWatcher on the spec's directory, filtered to the spec's
// name in code (so renames onto the name are seen whichever way the platform reports them).
public sealed class SpecFileWatcher : ISpecFileWatcher
{
    // How long a vanished file gets to reappear before it counts as deleted / renamed.
    internal static TimeSpan ReappearWindow { get; set; } = TimeSpan.FromMilliseconds(250);

    private readonly object _gate = new();
    private FileSystemWatcher? _watcher;
    private Timer? _vanishTimer;
    private string? _path;
    private string? _renamedTo;
    private int _generation;

    public event Action? Changed;

    public event Action? Deleted;

    public event Action<string>? Renamed;

    public void Watch(string path)
    {
        lock (_gate)
        {
            StopCore();
            var full = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(full);
            if (directory is null || !Directory.Exists(directory))
            {
                return;
            }

            _path = full;
            var generation = ++_generation;
            var watcher = new FileSystemWatcher(directory)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
            };
            watcher.Changed += (_, e) => OnPresent(generation, e.FullPath);
            watcher.Created += (_, e) => OnCreated(generation, e.FullPath);
            watcher.Deleted += (_, e) => OnVanished(generation, e.FullPath, null);
            watcher.Renamed += (_, e) =>
            {
                OnVanished(generation, e.OldFullPath, e.FullPath);
                OnPresent(generation, e.FullPath);
            };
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

    private void StopCore()
    {
        _generation++;
        _watcher?.Dispose();
        _watcher = null;
        _vanishTimer?.Dispose();
        _vanishTimer = null;
        _path = null;
        _renamedTo = null;
    }

    private bool IsOurs(int generation, string fullPath) =>
        generation == _generation && _path is not null && PathEquals(fullPath, _path);

    private void OnPresent(int generation, string fullPath)
    {
        lock (_gate)
        {
            if (!IsOurs(generation, fullPath))
            {
                return;
            }

            // Reappeared within the window: an atomic replace, not a delete.
            _vanishTimer?.Dispose();
            _vanishTimer = null;
            _renamedTo = null;
        }

        Changed?.Invoke();
    }

    // On Linux, inotify sends a rename as a moved-from/moved-to pair. .NET only joins them into one
    // Renamed event when both arrive in the same read, so under load a rename can show up as
    // Deleted(old) + Created(new). If another file appears in the folder while ours is missing
    // (within ReappearWindow), take it as the rename target (specs/spec-todo R7.5).
    private void OnCreated(int generation, string fullPath)
    {
        if (IsOurs(generation, fullPath))
        {
            OnPresent(generation, fullPath);
            return;
        }

        lock (_gate)
        {
            if (generation == _generation && _path is not null && _vanishTimer is not null && _renamedTo is null)
            {
                _renamedTo = fullPath;
            }
        }
    }

    private void OnVanished(int generation, string fullPath, string? renamedTo)
    {
        lock (_gate)
        {
            if (!IsOurs(generation, fullPath))
            {
                return;
            }

            _renamedTo = renamedTo;
            _vanishTimer?.Dispose();
            _vanishTimer = new Timer(_ => ConfirmVanished(generation), null, ReappearWindow, Timeout.InfiniteTimeSpan);
        }
    }

    private void ConfirmVanished(int generation)
    {
        string? renamedTo;
        lock (_gate)
        {
            if (generation != _generation || _path is null)
            {
                return;
            }

            _vanishTimer?.Dispose();
            _vanishTimer = null;
            if (File.Exists(_path))
            {
                renamedTo = null;
            }
            else
            {
                renamedTo = _renamedTo ?? string.Empty;
            }

            _renamedTo = null;
        }

        switch (renamedTo)
        {
            case null:
                Changed?.Invoke();
                break;
            case "":
                Deleted?.Invoke();
                break;
            default:
                Renamed?.Invoke(renamedTo);
                break;
        }
    }

    private static bool PathEquals(string a, string b) =>
        string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
