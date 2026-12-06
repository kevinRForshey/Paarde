using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

public class WorkingDirectoryContext : IWorkingDirectoryContext
{
    public event Action<string>? Changed;

    public string CurrentPath { get; private set; } = string.Empty;

    public void SetCurrent(string workingDirectoryPath)
    {
        CurrentPath = workingDirectoryPath ?? string.Empty;
        Changed?.Invoke(workingDirectoryPath!);
    }
}
