using Paarde.Core.ViewModels;

namespace Paarde.Core.Models;

public record ClaudeParsedResponse(string Tutorial, IReadOnlyList<ProposedFileChangeViewModel> Files)
{
    // specs/sdd-workflow R6.2: task IDs the agent says this change completes; empty when absent.
    public IReadOnlyList<string> CompletedTasks { get; init; } = [];
}
