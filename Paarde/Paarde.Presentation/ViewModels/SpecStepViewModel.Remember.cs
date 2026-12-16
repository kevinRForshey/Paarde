using Paarde.Core.Specs;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// Which spec the step opens when it's shown with none open.
public partial class SpecStepViewModel
{
    // The app starts with no project (SessionSettings), and opening one doesn't open a spec either:
    // the step asks the user to choose, unless they already opened one in the task editor or the
    // Specs tool window. LocalSettingsOptions.ReopenLastProject (the WinUI UI tests) brings back the
    // spec last used in the project, or the first one; so does building the step without options.
    private readonly bool _opensLastSpec;

    private async Task OpenSpecOnArrivalAsync()
    {
        var opened = Specs.FirstOrDefault(o => _spec.OpenSpecPath is { } p && PathEquals(o.Spec.TasksPath, p));
        if (!_opensLastSpec)
        {
            if (opened is not null)
            {
                await OpenAsync(opened.Spec, remember: false);
            }
            else
            {
                SyncSelection();
            }

            return;
        }

        var remembered = await RememberedSpecAsync();
        var choice = Specs.FirstOrDefault(o => o.Key == remembered) ?? opened ?? Specs[0];
        await OpenAsync(choice.Spec, remember: false);
    }

    private async Task<string?> RememberedSpecAsync()
    {
        var folder = _coordinator.WorkingDirectoryPath;
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        var map = await _settings.ReadSettingAsync<Dictionary<string, string>>(FlowSettingsKeys.LastSpecByFolder);
        return map is not null && map.TryGetValue(Path.GetFullPath(folder), out var key) ? key : null;
    }

    private async Task RememberSpecAsync(SpecFolder spec)
    {
        var folder = _coordinator.WorkingDirectoryPath;
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var map = await _settings.ReadSettingAsync<Dictionary<string, string>>(FlowSettingsKeys.LastSpecByFolder) ?? new();
        map[Path.GetFullPath(folder)] = SpecKey(spec);
        await _settings.SaveSettingAsync(FlowSettingsKeys.LastSpecByFolder, map);
    }
}
