using Paarde.Core.Review;

namespace Paarde.Core.Models;

// One step's selection state within a RunSessionFile - the persisted counterpart of
// ProposedHunk. Only what's needed to restore IsSelected is kept; DiffHunks/MatchedDiffHunks are
// derived state that ProposedFileChangeViewModel recomputes from OriginalContent/ProposedContent/
// EditedContent/Hunks on construction, so persisting them would be redundant - and IsApplied
// always resets to false on load anyway (OnOriginalContentChanged), so persisting it would be
// meaningless.
public record RunSessionHunk(string Title, string Explanation, string Snippet, HunkLocation? Location, bool IsSelected);

// One proposed file within a RunSession - the persisted counterpart of ProposedFileChangeViewModel.
// WholeFileSelected is only meaningful when Hunks is empty (the fallback whole-file selection,
// ProposedFileChangeViewModel.IsSelected when HasSelectableHunks is false); it's ignored otherwise.
public record RunSessionFile(
    string FilePath,
    string OriginalContent,
    string ProposedContent,
    string EditedContent,
    bool WholeFileSelected,
    IReadOnlyList<RunSessionHunk> Hunks);

// What a run was for. specs/sdd-workflow R4.4: a spec draft isn't a code change, so History labels
// it and startup doesn't restore it into Review. Sessions saved before this existed are Build.
public enum RunKind
{
    Build,
    SpecDraft,

    // specs/spec-closed-loop R4.4: an "Ask the agent to verify" run. Recorded on its own, never restored.
    Verify,
}

// A durable, on-disk snapshot of one prompt run: the exact prompt sent, the CLI's raw
// output, the parsed tutorial/files (with their current selections), and the apply-history entries
// recorded against this run so far. Written by IRunSessionStore.RecordRun right after a run
// completes and kept current by Resave as the user applies/undoes/reverts changes - see
// IRunSessionStore for exactly when each happens. Restored into the running app on launch by
// IRunSessionStore.RestoreLastSession, and listed/reopened read-only by the History page.
//
// UserPromptText is what the user actually typed into the Prompt page's text box - distinct from
// Prompt, which is the fully composed text sent to the CLI (instruction template + preset/depth
// guidance + attached context files + UserPromptText + working-directory suffix, see
// PromptViewModel.BuildFullPromptAsync). Re-running or forking a past prompt needs the
// former: resending the latter as-is through the normal pipeline would double up the instruction
// template. Defaults to "" so a session file written before this field existed still deserializes
// (Json.NET falls back to a constructor parameter's default when the JSON has no matching
// property) instead of throwing.
//
// Mode is the work mode whose agent session started the run (specs/code-mode T2, R5.7). It
// defaults to Spec for the same reason, so every session saved before Code mode existed reads as
// a Spec-mode run.
public record RunSession(
    string Id,
    DateTimeOffset StartedAt,
    string WorkingDirectoryPath,
    string Prompt,
    string RawOutput,
    string Tutorial,
    IReadOnlyList<RunSessionFile> Files,
    IReadOnlyList<ApplyHistoryEntry> ApplyLog,
    string UserPromptText = "",
    RunKind Kind = RunKind.Build,
    ReviewRecord? Review = null,
    WorkMode Mode = WorkMode.Spec)
{
    // Derived, not persisted-for-a-reason data - mirrors ApplyHistoryEntry.FileCount - for the
    // History page's master list to show without the view having to know Files is a list.
    public int FileCount => Files.Count;
}
