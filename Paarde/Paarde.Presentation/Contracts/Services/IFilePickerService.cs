namespace Paarde.Presentation.Contracts.Services;

public interface IFilePickerService
{
    // The Prompt page's context-file picker: any file type, multiple selection.
    Task<IReadOnlyList<string>> PickFilesAsync();

    // A picker with a title and file-type filters (specs/spec-todo R2.2). Returns an empty list
    // when the user cancels.
    Task<IReadOnlyList<string>> PickFilesAsync(FilePickerRequest request);
}

// Extensions include the leading dot, e.g. ".md".
public sealed record FileTypeFilter(string Name, IReadOnlyList<string> Extensions);

public sealed record FilePickerRequest(string Title, bool AllowMultiple, IReadOnlyList<FileTypeFilter> Filters);
