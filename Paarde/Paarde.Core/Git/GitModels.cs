namespace Paarde.Core.Git;

// One entry from `git status --porcelain=v2`. IndexStatus / WorkTreeStatus are porcelain's X / Y
// characters ('.' = unchanged); untracked files have both set to '?'.
public sealed record GitChange(
    string Path,
    char IndexStatus,
    char WorkTreeStatus,
    string? OriginalPath = null,
    bool IsConflicted = false)
{
    public bool IsUntracked => IndexStatus == '?';

    public bool IsStaged => !IsUntracked && !IsConflicted && IndexStatus != '.';

    public bool HasUnstagedChanges => IsUntracked || IsConflicted || WorkTreeStatus != '.';

    // A one-letter badge for the UI: the staged status if there is one, otherwise the work tree's.
    public string StatusLetter => IsUntracked ? "U" : IsConflicted ? "!" : (IndexStatus != '.' ? IndexStatus : WorkTreeStatus).ToString();
}

public sealed record GitRepositoryState(
    bool IsRepository,
    string? BranchName,
    bool IsDetached,
    bool HasCommits,
    string? Upstream,
    int Ahead,
    int Behind,
    IReadOnlyList<GitChange> Changes)
{
    public static GitRepositoryState NotARepository { get; } = new(false, null, false, false, null, 0, 0, []);

    public int StagedCount => Changes.Count(c => c.IsStaged);
}

public sealed record GitResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    // The most useful single line to show when an operation fails.
    public string Message => !string.IsNullOrWhiteSpace(StandardError) ? StandardError.Trim() : StandardOutput.Trim();

    public static GitResult Failure(string message) => new(-1, string.Empty, message);
}
