namespace Paarde.Core.Git;

// Epic 35 R6: the Git page's operations. Everything goes through the git CLI with an argument
// list; nothing here can discard work (NFR: no reset, clean, checkout --, force push), which
// GitCli enforces and GitServiceArgumentsTests guards.
public interface IGitService
{
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    Task<GitRepositoryState> GetStateAsync(string workingDirectoryPath, CancellationToken cancellationToken = default);

    // The file's content at HEAD, or null when it's new (or there is no HEAD yet).
    // specs/spec-closed-loop R2.6: tracked files plus untracked ones git doesn't ignore, relative with
    // '/' separators. Null when the folder isn't a repository or git isn't there.
    Task<IReadOnlyList<string>?> ListFilesAsync(string workingDirectoryPath, CancellationToken cancellationToken = default);

    Task<string?> GetHeadContentAsync(string workingDirectoryPath, string relativePath, CancellationToken cancellationToken = default);

    Task<GitResult> StageAsync(string workingDirectoryPath, IReadOnlyList<string> relativePaths, CancellationToken cancellationToken = default);

    Task<GitResult> UnstageAsync(string workingDirectoryPath, IReadOnlyList<string> relativePaths, bool hasCommits, CancellationToken cancellationToken = default);

    Task<GitResult> InitAsync(string workingDirectoryPath, CancellationToken cancellationToken = default);

    Task<bool> IsValidBranchNameAsync(string workingDirectoryPath, string branchName, CancellationToken cancellationToken = default);

    Task<GitResult> CreateBranchAsync(string workingDirectoryPath, string branchName, CancellationToken cancellationToken = default);

    Task<GitResult> CommitAsync(string workingDirectoryPath, string message, CancellationToken cancellationToken = default);

    // Pushes the current branch; with no upstream yet, pushes to origin with -u. Never forced.
    Task<GitResult> PushAsync(string workingDirectoryPath, string branchName, bool hasUpstream, CancellationToken cancellationToken = default);
}
