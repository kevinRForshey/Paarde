using Microsoft.Windows.Storage.Pickers;

using Paarde.Presentation.Contracts.Services;

namespace Paarde.WinUI.Services;

// Windows App SDK's own pickers (Microsoft.Windows.Storage.Pickers), not the UWP-era
// Windows.Storage.Pickers: these take the window's id directly instead of needing
// InitializeWithWindow interop, return plain paths, and also work when the app runs elevated.
// These pickers have no title; FilePickerRequest.Title is only shown by the Avalonia front end.
public class FilePickerService : IFilePickerService
{
    public Task<IReadOnlyList<string>> PickFilesAsync() =>
        PickFilesAsync(new FilePickerRequest("Select context file(s)", AllowMultiple: true, Filters: []));

    public async Task<IReadOnlyList<string>> PickFilesAsync(FilePickerRequest request)
    {
        if (App.MainWindow is not { } window)
        {
            return Array.Empty<string>();
        }

        var picker = new FileOpenPicker(window.AppWindow.Id);
        var extensions = request.Filters.SelectMany(f => f.Extensions).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (extensions.Count == 0)
        {
            picker.FileTypeFilter.Add("*");
        }
        else
        {
            foreach (var extension in extensions)
            {
                picker.FileTypeFilter.Add(extension);
            }
        }

        if (request.AllowMultiple)
        {
            var files = await picker.PickMultipleFilesAsync();
            return files.Select(file => file.Path).ToArray();
        }

        var single = await picker.PickSingleFileAsync();
        return single is null ? Array.Empty<string>() : [single.Path];
    }
}
