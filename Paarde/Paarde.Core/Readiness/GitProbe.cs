using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;

namespace Paarde.Core.Readiness;

// specs/ease-of-use R1.1 (git row). PATH lookup first (no process), then one
// `git rev-parse --is-inside-work-tree`. Not a repository is a warning: Paarde still works,
// the Save step just can't commit until one is initialized.
public sealed class GitProbe(IBuildTestRunner runner, string? pathVariable = null) : IReadinessProbe
{
    public ReadinessCheckKind Kind => ReadinessCheckKind.Git;

    public async Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken)
    {
        if (!ExecutablePathResolver.ExistsOnPath("git", pathVariable))
        {
            return new(ReadinessState.Failed, "git wasn't found", "Install git to save your work as commits.");
        }

        var result = await runner.RunAsync("git rev-parse --is-inside-work-tree", context.ProjectFolder, cancellationToken);
        return result.ExitCode == 0 && result.StandardOutput.Trim() == "true"
            ? new(ReadinessState.Ok, "Git repository")
            : new(ReadinessState.Warning, "Not a git repository yet", "You can still build. Initialize one to save your work as commits.");
    }
}
