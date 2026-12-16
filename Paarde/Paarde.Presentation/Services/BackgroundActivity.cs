using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// The app-wide IBackgroundActivity: a list of running tasks, newest last. Begin/Dispose can come
// from any thread (the runner's continuations aren't always on the UI thread), so the list is
// locked and the bindable properties are refreshed through IUiDispatcher.
public sealed partial class BackgroundActivity : ObservableObject, IBackgroundActivity
{
    private readonly IUiDispatcher _uiDispatcher;
    private readonly List<Entry> _running = [];
    private readonly object _gate = new();

    public BackgroundActivity(IUiDispatcher uiDispatcher)
    {
        _uiDispatcher = uiDispatcher;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreText))]
    private bool isBusy;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreText))]
    private int count;

    // "+1 more" beside the description when several tasks overlap; "" otherwise.
    public string MoreText => Count > 1 ? $"+{Count - 1} more" : string.Empty;

    public IDisposable Begin(string description)
    {
        var entry = new Entry(this, description);
        lock (_gate)
        {
            _running.Add(entry);
        }

        _uiDispatcher.Post(Publish);
        return entry;
    }

    private void End(Entry entry)
    {
        lock (_gate)
        {
            if (!_running.Remove(entry))
            {
                return;
            }
        }

        _uiDispatcher.Post(Publish);
    }

    private void Publish()
    {
        lock (_gate)
        {
            Count = _running.Count;
            Description = _running.Count > 0 ? _running[^1].Description : string.Empty;
            IsBusy = _running.Count > 0;
        }
    }

    private sealed class Entry(BackgroundActivity owner, string description) : IDisposable
    {
        public string Description { get; } = description;

        public void Dispose() => owner.End(this);
    }
}

// Disposing null-safely, for view models whose activity is optional (tests don't supply one).
public static class BackgroundActivityExtensions
{
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }

    public static IDisposable Track(this IBackgroundActivity? activity, string description) =>
        activity?.Begin(description) ?? Nothing.Instance;

    // For a view model's own busy flag (IsBusy, IsRunning): call from its On…Changed hook with the
    // token it keeps. Begins when the flag turns on, ends when it turns off, whichever code path
    // set it.
    public static IDisposable? Follow(this IBackgroundActivity? activity, IDisposable? token, bool busy, string description)
    {
        if (busy)
        {
            return token ?? activity.Track(description);
        }

        token?.Dispose();
        return null;
    }
}
