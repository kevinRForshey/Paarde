namespace Paarde.Core.Models;

// One path's stage-0 entry in the git index. RepoPath is relative to the repository root, as git
// spells it (`ls-files --full-name`), so a restore never depends on how the proposal spelled the
// path. Mode and ObjectId are null for a path the index doesn't have (a new or untracked file):
// restoring that removes it from the index again and leaves the file on disk alone.
public sealed record GitIndexEntry(string RepoPath, string? Mode, string? ObjectId)
{
    public static GitIndexEntry NotInIndex(string repoPath) => new(repoPath, null, null);

    public bool IsInIndex => ObjectId is not null;
}

// What staging did to one path's index entry: Before is the entry Undo or Revert puts back, After
// is what Paarde left there. A restore only happens while the index still holds After, so anything
// the user staged or committed since is never overwritten.
public sealed record GitIndexChange(GitIndexEntry Before, GitIndexEntry After);
