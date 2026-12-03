using Avalonia.Platform.Storage;

using Paarde.Presentation.Contracts.Services;

namespace Paarde.Avalonia.Services;

public class FilePickerService : IFilePickerService
{
    public Task<IReadOnlyList<string>> PickFilesAsync() =>
        PickFilesAsync(new FilePickerRequest("Select context file(s)", AllowMultiple: true, Filters: []));

    public async Task<IReadOnlyList<string>> PickFilesAsync(FilePickerRequest request)
    {
        var topLevel = App.MainWindow;
        if (topLevel == null)
        {
            return Array.Empty<string>();
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = request.Title,
            AllowMultiple = request.AllowMultiple,
            FileTypeFilter = request.Filters.Count == 0
                ? null
                : request.Filters
                    .Select(f => new FilePickerFileType(f.Name) { Patterns = f.Extensions.Select(e => "*" + e).ToArray() })
                    .Append(FilePickerFileTypes.All)
                    .ToArray(),
        });

        return files
            .Select(file => file.TryGetLocalPath())
            .Where(path => path != null)
            .Select(path => path!)
            .ToArray();
    }
}
