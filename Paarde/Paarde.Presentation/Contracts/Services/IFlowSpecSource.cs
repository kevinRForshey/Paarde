using Paarde.Presentation.Models;

namespace Paarde.Presentation.Contracts.Services;

// Epic 35: what the Test and Git steps need from the open spec (implemented by SpecTodoViewModel).
public interface IFlowSpecSource
{
    string? OpenSpecPath { get; }

    string? OpenSpecDisplayName { get; }

    IReadOnlyList<string> GetOpenItemTitles();

    IReadOnlyList<string> GetDoneItemTitles();
}

// Epic 35: prefills Compose (implemented by PromptViewModel).
public interface IPromptLauncher
{
    void LoadLaunchRequest(PromptLaunchRequest request);
}
