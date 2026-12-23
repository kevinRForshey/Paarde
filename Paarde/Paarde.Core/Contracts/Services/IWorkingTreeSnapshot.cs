namespace Paarde.Core.Contracts.Services;

// specs/code-mode T19 (R9.6, R9.8, R9.9): a file changed since a hand edit started, with line counts.
public sealed record ChangedFile(string Path, int Added, int Removed);

// specs/code-mode T19, design §7 "Snapshot": records the project's working tree when a hand edit
// starts, without touching the index, the stash list or any file, and lists what changed since. The
// ref is a string so it survives a restart (R9.8).
public interface IWorkingTreeSnapshot
{
    string Create(string projectRoot);

    // Paths relative to projectRoot with '/' separators.
    IReadOnlyList<ChangedFile> ChangedSince(string projectRoot, string snapshotRef);

    // The file's content when the snapshot was taken; null when it didn't exist or isn't known.
    string? ReadBefore(string projectRoot, string snapshotRef, string relativePath);
}
