using Paarde.Core.Models;
using Paarde.Core.Review;

namespace Paarde.Core.Contracts.Services;

// Persists a durable record of each prompt run to disk. Registered as a singleton (like
// IPromptResultStore/IApplyHistoryLog) so it survives page navigation and can observe both stores
// directly rather than having their state threaded through every call.
public interface IRunSessionStore
{
    // Starts a new session: caches prompt/rawOutput/userPromptText, then writes a snapshot of the
    // current IPromptResultStore (Tutorial/Files/WorkingDirectoryPath) and IApplyHistoryLog to a new
    // file. Called once per completed run (success or failure) - never for a run that was cancelled
    // or threw before producing a CLI result, since there's nothing meaningful to persist for those.
    // userPromptText is what the user typed into the Prompt page, as opposed to prompt, which is the
    // fully composed text actually sent to the CLI - see RunSession.UserPromptText for why both are
    // kept (T7.2.3: re-running/forking a past prompt needs the former, not the latter).
    void RecordRun(string prompt, string rawOutput, string userPromptText, RunKind kind = RunKind.Build);

    // Re-reads the current IPromptResultStore (picking up any selection changes) and
    // IApplyHistoryLog (picking up newly recorded apply/undo/revert entries) and rewrites the most
    // recent session's file with them, keeping its cached prompt/rawOutput unchanged. A no-op if
    // RecordRun hasn't been called yet.
    void Resave();

    // specs/spec-closed-loop R4.4: writes a session for a side run (Verify) with no files or apply
    // log, without making it the active session, so the Build session's Resave keeps its own file.
    // Returns the session's id.
    string RecordStandaloneRun(string workingDirectory, string prompt, string rawOutput, string userPromptText, RunKind kind);

    // specs/enforced-code-review R7.1: the code review that was done before the latest apply,
    // saved on the active session (replacing any earlier record). Does nothing with no session.
    void AttachReview(ReviewRecord record);

    // Loads the most recently recorded Build session (spec drafts are skipped, R4.4) (by its sortable filename, newest last) and pushes
    // it into IPromptResultStore and IApplyHistoryLog, so the app comes back up showing the same
    // tutorial/diffs and apply history it had when it last closed. Also adopts the loaded
    // session as the active one, so a later Resave() keeps updating that same file instead of
    // leaving it behind. Returns null (and touches neither store) if no session has ever been
    // recorded.
    RunSession? RestoreLastSession();

    // Lists every recorded session, newest first, for the History page. Does not touch
    // IPromptResultStore/IApplyHistoryLog or _active - purely a read of what's on disk.
    IReadOnlyList<RunSession> ListSessions();
}
