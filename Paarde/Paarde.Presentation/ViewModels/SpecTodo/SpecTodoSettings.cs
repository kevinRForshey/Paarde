using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.SpecTodo;

// The ToDo page's remembered settings for the current working directory, written through
// SpecTodoWorkspaceStore: at once for a deliberate change, or once a burst (rows being expanded
// and collapsed) has settled. Without a working directory nothing is written.
internal sealed class SpecTodoSettings
{
    private readonly SpecTodoWorkspaceStore _store;
    private readonly IUiTimer _debounce;
    private readonly Action<Task> _track;
    private string _workingDirectory = string.Empty;

    // track receives each write so the page can log a failure and tests can await it.
    public SpecTodoSettings(SpecTodoWorkspaceStore store, IUiDispatcher dispatcher, TimeSpan debounce, Action<Task> track)
    {
        _store = store;
        _track = track;
        _debounce = dispatcher.CreateTimer(debounce, SaveNow);
    }

    public SpecTodoWorkspaceState State { get; private set; } = new();

    public bool IsLoaded => _store.IsLoaded;

    // Loads the store (once) and switches to workingDirectory's state; a blank one gets a
    // throwaway state.
    public async Task SwitchToAsync(string workingDirectory)
    {
        await _store.LoadAsync();
        _workingDirectory = workingDirectory;
        State = string.IsNullOrWhiteSpace(workingDirectory) ? new SpecTodoWorkspaceState() : _store.For(workingDirectory);
    }

    public void SaveNow()
    {
        _debounce.Stop();
        _track(string.IsNullOrWhiteSpace(_workingDirectory) ? Task.CompletedTask : _store.SaveAsync());
    }

    public void SaveSoon()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    public void Stop() => _debounce.Stop();
}
