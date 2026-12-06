using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeFilePickerService : IFilePickerService
{
    public IReadOnlyList<string> FilesToReturn { get; set; } = Array.Empty<string>();

    public FilePickerRequest? LastRequest { get; private set; }

    public Task<IReadOnlyList<string>> PickFilesAsync() => Task.FromResult(FilesToReturn);

    public Task<IReadOnlyList<string>> PickFilesAsync(FilePickerRequest request)
    {
        LastRequest = request;
        return Task.FromResult(FilesToReturn);
    }
}
