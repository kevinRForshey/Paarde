namespace Paarde.Core.Models;

// One file's content immediately before a specific ApplySelected batch wrote it - the
// per-batch counterpart to IApplyBackupStore's session-wide baseline, used to undo just the most
// recent apply even when a file has been written more than once in the session.
//
// Staging is what this batch's `git add` did to the file's index entry, or null when it changed
// nothing Paarde can put back (staging off, not a repository, a path mid-merge). Undo restores it so
// the applied version doesn't stay staged after the working tree goes back.
public record AppliedFileChange(string FilePath, string ContentBeforeApply)
{
    public GitIndexChange? Staging { get; init; }
}
