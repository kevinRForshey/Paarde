using Microsoft.Extensions.Logging;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.SpecTodo;

// The ToDo page's remembered state, one SpecTodoWorkspaceState per working directory, stored as a
// single settings value. Loaded once; unreadable settings start empty rather than failing the page.
internal sealed class SpecTodoWorkspaceStore
{
    private readonly ILocalSettingsService _settings;
    private readonly ILogger _logger;
    private Dictionary<string, SpecTodoWorkspaceState>? _workspaces;

    public SpecTodoWorkspaceStore(ILocalSettingsService settings, ILogger logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public bool IsLoaded => _workspaces is not null;

    public async Task LoadAsync()
    {
        if (_workspaces is not null)
        {
            return;
        }

        try
        {
            _workspaces = await _settings.ReadSettingAsync<Dictionary<string, SpecTodoWorkspaceState>>(SpecTodoSettingsKeys.Workspaces);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogError(ex, "Failed to load Spec ToDo settings.");
        }

        _workspaces ??= new Dictionary<string, SpecTodoWorkspaceState>();
    }

    // The state for workingDirectory, created on first use. Call LoadAsync first.
    public SpecTodoWorkspaceState For(string workingDirectory)
    {
        if (_workspaces is null)
        {
            throw new InvalidOperationException("LoadAsync must run before For.");
        }

        var key = SpecPaths.Normalize(workingDirectory);
        if (!_workspaces.TryGetValue(key, out var state))
        {
            state = new SpecTodoWorkspaceState();
            _workspaces[key] = state;
        }

        return state;
    }

    public async Task SaveAsync()
    {
        if (_workspaces is null)
        {
            return;
        }

        try
        {
            await _settings.SaveSettingAsync(SpecTodoSettingsKeys.Workspaces, _workspaces);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Failed to save Spec ToDo settings.");
        }
    }
}
