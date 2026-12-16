using System.Collections.ObjectModel;
using Paarde.Core.Contracts.Services;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Services;

// Moved out of MainViewModel (specs/passenger-style-shell T4) so the toolbar can share it.
public sealed class RecentProjectsService : IRecentProjects
{
    public const int MaxRecentProjects = 6;

    private readonly IRunSessionStore _runSessionStore;
    private readonly ILocalSettingsService _settings;
    private readonly PromptViewModel _prompt;
    private readonly IFolderPickerService _folderPicker;

    public RecentProjectsService(IRunSessionStore runSessionStore, ILocalSettingsService settings, PromptViewModel prompt, IFolderPickerService folderPicker)
    {
        _runSessionStore = runSessionStore;
        _settings = settings;
        _prompt = prompt;
        _folderPicker = folderPicker;
    }

    public ObservableCollection<string> Items { get; } = [];

    public void Refresh()
    {
        var paths = _prompt.RecentWorkingDirectories
            .Concat(_runSessionStore.ListSessions().Select(s => s.WorkingDirectoryPath))
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxRecentProjects)
            .ToList();

        if (paths.SequenceEqual(Items))
        {
            return;
        }

        Items.Clear();
        foreach (var path in paths)
        {
            Items.Add(path);
        }
    }

    public async Task OpenAsync(string path)
    {
        _prompt.WorkingDirectoryPath = path;
        await _settings.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, path);
    }

    public async Task<bool> PickAndOpenAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (folder is null)
        {
            return false;
        }

        await OpenAsync(folder);
        return true;
    }
}
