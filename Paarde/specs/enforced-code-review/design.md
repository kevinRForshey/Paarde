# Design — Enforced code review

Implements `requirements.md` (proposed Epic 37). Read that first.

## Summary

| Layer | New / changed | Responsibility |
|---|---|---|
| `Paarde.Core/Review/` (new) | `ReviewMode`, `ReviewPolicy`, `ChangeSetSize`, `ReviewItem`, `ReviewItemKind`, `ReviewItemStatus`, `ReviewGate`, `ReviewQuestion`, `ReviewQuestionParser`, `ReviewQuestionValidator`, `QuestionPicker`, `LocalQuestionGenerator`, `ReviewPolicyFile`, `ReviewRecord` | Pure, UI-free rules: what needs review, whether Apply/Approve is allowed, question parsing, local questions, random choice, repo policy. Fully unit-tested. |
| `Paarde.Core` (changed) | `RunKind.ReviewQuestions`, `RunSession.Review`, `Prompts/ReviewQuestionsV1.txt`, `RequirementIndex` (keeps each requirement's text) | Recording and the question prompt. |
| `Paarde.Presentation` (new) | `CodeReviewViewModel`, `ReviewItemViewModel`, `ReviewQuestionViewModel`, `ReviewQuestionService`, `CodeReviewSettingsKeys`, `SpecApprovalCheckViewModel` | Gate state on screen, background question generation, invalidation. |
| `Paarde.Presentation` (changed) | `BuildStepViewModel`, `TutorialViewModel`, `TutorialStepViewModel`, `SpecWorkspaceViewModel`, `SpecStepViewModel`, `SettingsViewModel`, `HistoryViewModel`, `GitViewModel` | Plug the gate into Apply, per-step apply, Approve, Settings, History and commit. |
| `Paarde.Avalonia` (new/changed) | `CodeReviewView`, `ReviewQuestionControl`, `BuildStepView`, `SpecStepView`, `SettingsView` | Views only. |
| `Paarde.WinUI` | Follow-up tasks W1–W4 | Same view-models, built on Windows. |

The flow rail, `FlowStep` and `FlowCoordinator` don't change. Code review is a sub-state of the
Build step's existing `BuildPhase.Review`, and spec questions sit inside the Spec step's Approve.

## Core model (`Paarde.Core/Review`)

```csharp
public enum ReviewMode { Off, Required, SuperStrict }

public sealed record ReviewPolicy(ReviewMode Mode, int LargeFileThreshold, int LargeLineThreshold)
{
    public static ReviewPolicy Default { get; } = new(ReviewMode.Off, 20, 1000);
    public bool IsEnforced => Mode != ReviewMode.Off;
}

public sealed record ChangeSetSize(int Files, int ChangedLines)
{
    // Counts selected hunks only (R5.6): lines added + removed across selected hunks, and files
    // with at least one selected hunk (or WholeFileSelected).
    public static ChangeSetSize Measure(IEnumerable<ReviewInput> files);
    public bool IsLarge(ReviewPolicy p) => Files > p.LargeFileThreshold || ChangedLines > p.LargeLineThreshold;
}

public enum ReviewItemKind { CodeFile, SpecFileInChange, SpecCheck }

public enum ReviewItemStatus { NotReviewed, Question, Blocked, Reviewed, ChangedSinceReview }

public sealed record ReviewRequirement(bool NeedsCheckbox, bool NeedsQuestion, bool Optional);
```

`ReviewInput` is a plain record (`FilePath`, `SelectedContent`, `AddedLines`, `RemovedLines`) built
by Presentation from `ProposedFileChangeViewModel.BuildSelectedContent()` and its selected hunks, so
Core never sees view-models.

### `ReviewGate`

One static, table-driven function holds every rule:

```csharp
public static class ReviewGate
{
    // What each item needs, given the policy and the change set.
    public static IReadOnlyList<ReviewItemPlan> Plan(
        ReviewPolicy policy,
        IReadOnlyList<ReviewInput> files,
        Func<string, bool> isSpecDocument,                 // SpecFolderDiscovery-based (R4.1)
        IReadOnlyList<string> activeSpecDocuments);         // docs of the spec being built (R5.4)

    // Can Apply run for these items? Returns the blocking reason for R2.6 / R9.3-style text.
    public static GateResult Evaluate(IReadOnlyList<ReviewItemState> items);
    public static GateResult EvaluateFile(ReviewItemState item);   // per-step apply (R5.7)
}
```

| Mode | Size | Code file | Spec doc in change | Spec check rows |
|---|---|---|---|---|
| Off | any | — | — | none |
| Required | normal | checkbox | checkbox + question | none |
| Required | large, spec active | checkbox | checkbox + question | one per active spec doc, question |
| Required | large, no spec | checkbox (R5.5) | checkbox + question | none |
| Super strict | normal | question + checkbox | question + checkbox | none |
| Super strict | large, spec active | optional | question + checkbox | one per active spec doc, question |
| Super strict | large, no spec | question + checkbox (R5.5) | question + checkbox | none |

`policy` here is always the *effective* policy (local merged with the repo policy file, below).
Tests cover every row, plus the threshold edges (exactly 20 files is *not* large) and the
hunk-deselection case that moves a change under the threshold.

### Review state and invalidation

```csharp
public sealed record ReviewItemState(
    ReviewItemPlan Plan,
    ReviewItemStatus Status,
    string? ReviewedContentHash,   // SpecContentHash.Compute(SelectedContent) when ticked
    bool QuestionPassed,
    QuestionSource? PassedWith);   // Llm | Local, for the record (R7.1)
```

Hashing reuses `SpecContentHash` (CRLF/trailing-whitespace normalization), so a line-ending-only
re-save doesn't invalidate. `ReviewInvalidation.Apply(oldStates, newInputs)` compares hashes and
returns the new states: a changed hash gives `ChangedSinceReview` with the checkbox cleared and, in
Super strict, `QuestionPassed = false` (R6.1). A new path gives `NotReviewed` (R6.2), and a removed
path (all hunks deselected) drops out (R2.7).

### Questions

```csharp
public sealed record ReviewQuestion(
    string Id, string FilePath, string Text,
    IReadOnlyList<string> Options, int CorrectIndex,
    string Explanation, int StartLine, int EndLine);
```

- **`ReviewQuestionParser`** reads the runner's JSON (below), tolerating a fenced code block
  around it, the same way `StructuredResponseParser` does. Unknown fields are ignored.
- **`ReviewQuestionValidator`** enforces R3.8: exactly 4 distinct, non-empty options, `CorrectIndex`
  in 0..3, `1 ≤ StartLine ≤ EndLine ≤ lineCount(file)`, and non-empty text and explanation. It
  returns the valid questions and why each invalid one was dropped (logged, not shown).
- **`QuestionPicker`** (`Random` injected, NFR-2): `Pick(pool, alreadyAsked)` returns a random
  unasked question with its options shuffled and `CorrectIndex` remapped, or `null` when the pool
  is used up (the caller then regenerates, R3.7).

### `LocalQuestionGenerator` (R3.9–R3.11)

The no-LLM fallback. `Generate(ReviewInput file, IReadOnlyList<ReviewInput> changeSet, SpecDocKind? kind, Random rng)`
returns 0..n `ReviewQuestion`s (with `Source = Local`), built from:

| File | Question | Correct | Distractors |
|---|---|---|---|
| Code, has added lines | Which of these lines does this change add? | a selected added line | removed lines, then unchanged lines of the same file |
| Code, has removed lines | Which of these lines does this change remove? | a selected removed line | added lines, then unchanged lines |
| Code, new file | Which of these lines is in this new file? | a line of the file | lines from other files in the change set |
| `requirements.md` | Which requirement says: '…'? / What does R2.3 say? | the ID / its text | other IDs / other requirements' text |
| `tasks.md` | Which requirement does task T5 cover? / Which of these is a task in this list? | a referenced ID / a task | unreferenced IDs / requirement or heading text |
| `design.md`, other Markdown | Which section contains: '…'? | the sentence's heading | other headings |

Candidates are lines or sentences with ≥ 12 non-whitespace characters that aren't only
punctuation/braces, deduplicated after trimming. A kind is skipped unless it has 1 correct and 3
distinct distractors. `RequirementIndex.Parse` is extended to keep each ID's first line of text
(`TextOf(id)`); its existing callers are unaffected. `StartLine`/`EndLine` point at the correct
line, so **Show lines** works for local questions too.

### Prompt: `Prompts/ReviewQuestionsV1.txt`

Embedded resource like the other prompt templates. Input: for each file, path, the diff (selected
hunks) and the full selected content, numbered. Instructions in short form:

- Write 3 multiple-choice questions per file that someone who read the change carefully can
  answer, and someone who skimmed can't.
- Ask about behaviour, intent, edge cases handled, or which requirement a change serves. Don't ask
  about line numbers, formatting, names alone, or anything answerable without reading the file.
- 4 options each, one correct, plausible distractors drawn from the same file.
- For spec documents: ask what a requirement demands, what is a non-goal, which phase or
  component owns a behaviour, or how an acceptance criterion is checked.

Output schema:

```json
{"files":[{"path":"src/Foo.cs","questions":[
  {"text":"…","options":["…","…","…","…"],"correct":2,"explanation":"…","lines":[40,58]}]}]}
```

Files are batched so each prompt stays under 60 KB (the `SpecPrompts` cap). A file too large for
one batch on its own is truncated to its selected hunks plus 20 lines of context around each.

## Presentation

### `ReviewQuestionService`

Wraps `ILlmRunner` (through `LlmRunnerSelector`, like `SpecDraftRunner`):

```csharp
public interface IReviewQuestionService
{
    Task<QuestionBatchResult> GenerateAsync(IReadOnlyList<ReviewInput> files, CancellationToken ct);
}
```

- Runs with no resumed session id, so the questions don't come from the context that wrote the
  code (R3.2).
- Records a `RunSession` with `Kind = RunKind.ReviewQuestions` and no files, so History can list it
  without treating it as a code change (R3.12). `RunKind` gains the value. Sessions saved before
  it existed still read as `Build`.
- Never throws to the caller: failures come back as `QuestionBatchResult.Failed(reason)`. Follows
  ADR 0006.
- On failure, or for any file the LLM returned no valid question for, it calls
  `LocalQuestionGenerator` and returns those questions marked `Local` (R3.9). A file with neither
  comes back as `Blocked` (R3.10).
- Results are cached per `(path, contentHash)` for the session, so re-opening a file or flipping
  the mode doesn't re-ask the LLM.

### `CodeReviewViewModel`

Owned by `BuildStepViewModel` and constructed when a run's proposals land in `TutorialViewModel.Files`.

- Holds `ObservableCollection<ReviewItemViewModel> Items`, ordered Spec check rows first, then spec
  documents in the change, then code files by path.
- Subscribes to `TutorialViewModel.Files` changes and to each `ProposedFileChangeViewModel`'s
  `EditedContent` / hunk `IsSelected` changes. Any change is debounced for 250 ms, then rebuilds
  `ReviewInput`s and runs `ReviewInvalidation` + `ReviewGate.Plan` (R6).
- Subscribes to the review-mode settings (R1.3) and re-plans when they change.
- Starts `GenerateAsync` in the background for every item whose plan needs a question, as soon as
  it's planned (R3.3). One generation at a time per item, and the token is cancelled when a new
  Build run starts.
- Exposes `Progress` ("5 of 8 files reviewed"), `NextUnreviewedCommand`, `Gate` (`GateResult`), and
  `BlockingReason` for the footer.
- For `SpecCheck` items, watches the spec document on disk with the existing debounced watcher from
  `SpecWorkspaceViewModel` (R6.3).

`ReviewItemViewModel` holds the item's state and commands:

- `IsReviewed` (two-way checkbox, shown only in the selected file's review panel, R2.4). Its setter
  refuses `true` unless `CanTick`, and `CanTickReason` gives the text shown under it.
- `Question` (`ReviewQuestionViewModel?`): `Options`, `SelectedIndex`, `SubmitCommand`, `Feedback`,
  `IsPassed`, `IsLocal` (shows the "here's one from the change itself" note), `IsBlocked` and
  `TryAgainCommand`. Try again on a local or blocked question asks the LLM again and, on success,
  replaces the pool.

### Hooking the gate into apply

- **`TutorialViewModel.ApplySelectedAsync`** gets an injected `IReviewGateSource` (implemented by
  `CodeReviewViewModel`, and a no-op when the mode is Off). At the top: if `!gate.Evaluate().IsOpen`,
  set `ApplyStatusMessage` to the blocking reason and return. `ApplySelectedCommand.CanExecute`
  follows the gate too. Both layers are needed: the command state drives the button, and the early
  return stops palette and shortcut invocations (R5.8).
- **`TutorialStepViewModel`**'s per-step apply checks `EvaluateFile` for its file the same way
  (R5.7).
- **`BuildStepViewModel`**: in `BuildPhase.Review`, `ShowCodeReview => policy.IsEnforced`. The
  footer's primary stays "Apply N changes", and the disabled reason comes from
  `CodeReviewViewModel.BlockingReason`.
- After a successful apply, `CodeReviewViewModel.ToRecord()` is written into the run's
  `RunSession.Review` through `IRunSessionStore.Resave` (R7.1).

### Spec step: question before Approve (R4.2, R4.3)

`SpecWorkspaceViewModel.ApproveAsync(phase)` gains a check before its existing confirmations:

```
if policy.IsEnforced
   and specApprovalChecks.PassedHash(phase) != SpecContentHash.Compute(document)
       → raise ApprovalCheckRequested(phase); return false
```

`SpecApprovalCheckViewModel` (one per phase) reuses `ReviewQuestionViewModel` and
`IReviewQuestionService` over the single phase document. The Spec step shows it inline in the phase
view, below the document, replacing the Approve area until it's passed. A pass stores the document
hash in memory (`PassedHash`). Approve then continues through the existing Epic 36 confirmations.
Passed hashes aren't written to `spec.json`, because `spec.json` is committed and a quiz pass is a
local, per-user fact.

`SpecStepViewModel`'s headline and primary table gains one row: when the check is pending, the
headline reads "Answer a question about the design to approve it." and the primary becomes
**Answer to approve**, which focuses the question.

### Repository policy (R8)

`Paarde.Core/Review/ReviewPolicyFile`:

```csharp
public sealed record RepoReviewPolicy(ReviewMode? MinimumMode, int? LargeFileThreshold,
                                      int? LargeLineThreshold, bool? CommitTrailer, string? Problem);
public static class ReviewPolicyFile
{
    public const string RelativePath = ".paarde/review-policy.json";
    public static RepoReviewPolicy? Read(string projectRoot);   // null = no file; never throws
    public static void Write(string projectRoot, RepoReviewPolicy p);  // temp + rename (R8.7 only)
    public static ReviewPolicy Merge(ReviewPolicy local, RepoReviewPolicy? repo);
}
```

`Read` maps a malformed file or unknown mode to `MinimumMode = Required` with `Problem` set (fail
closed, R8.6). `Merge` takes the max mode (`Off < Required < SuperStrict`), the min of each
threshold, and OR of the trailer. Same JSON options as `SpecStatusFile`.

`IReviewPolicyProvider` exposes `Local`, `Repo`, and `Effective`. It re-reads the repo file when
`WorkingDirectoryContext` changes and on a debounced file watch, and raises `PolicyChanged`.

### Settings

`CodeReviewSettingsKeys`: `ReviewMode` (string enum, default `Off`), `LargeFileThreshold` (20),
`LargeLineThreshold` (1000), `AddCommitTrailer` (false). `SettingsViewModel` gets a Code review
section with a radio group for the mode, two numeric boxes clamped to ≥ 1, and the trailer toggle.
Lowering the mode goes through `IDialogService.ConfirmAsync` (R1.4), and cancelling reverts the
radio selection. Mode options below the repo minimum are disabled with the R8.3 reason, and
thresholds above the repo's show a note that the project's value applies. **Create project policy
from my settings** confirms, then calls `ReviewPolicyFile.Write` (R8.7). The `IReviewPolicyProvider`
singleton (above) raises `PolicyChanged`.
`CodeReviewViewModel`, `SpecWorkspaceViewModel` and the R1.5 badge subscribe to it.

### History and commit

- `RunSession` gains `ReviewRecord? Review = null` (defaulted, so old session files still load).
  `ReviewRecord(ReviewMode Mode, bool FromRepoPolicy, bool WasLarge, IReadOnlyList<ReviewRecordFile> Files)`, with
  `ReviewRecordFile(string Path, ReviewItemKind Kind, ReviewItemStatus Status, int QuestionsAnswered, int WrongAnswers, QuestionSource? PassedWith)`.
- `HistoryViewModel` row text appends `ReviewRecord.Summary()` (R7.2), and `ReviewQuestions` runs
  get a "Review questions" label.
- `GitViewModel`'s commit message builder appends the trailer when the setting is on and the
  commit includes files from a run that has a `ReviewRecord` (R7.3).

## Views (Avalonia)

- **`CodeReviewView`** (inside `BuildStepView` when `ShowCodeReview`): a two-column layout reusing
  the existing review file list on the left (status icon + size chip per row, "optional" tag on
  large changes) and `DiffsDetailControl` on the right, with `ReviewQuestionControl` and the
  checkbox under the diff. Progress header with **Next unreviewed**. At narrow widths (< 900 px)
  the list collapses into a drop-down above the diff, matching the existing Build step behaviour.
- **`ReviewQuestionControl`**: question text, four radio options (keys 1–4), **Submit**, then
  feedback (green ✓ or red ✗ + correct answer + explanation + **Show lines** which scrolls the diff
  to `StartLine..EndLine`). It's used by both `CodeReviewView` and `SpecStepView`.
- **Badge** (R1.5, R8.4): a small pill in the Build and Spec step headers bound to
  `IReviewPolicyProvider`, plus a warning InfoBar when the repo policy has a `Problem` (R8.6).

## Error handling

- LLM question generation failure → local questions, with **Try again** for an LLM one. No local
  question possible → item is **Blocked** with the reason and only **Try again**; Apply stays
  locked. Never a modal, never a crash (ADR 0006).
- Parser/validator drop everything → treated as a generation failure.
- Malformed `.paarde/review-policy.json` → enforce Required and show a warning (R8.6).
- Runner cancelled (new Build run, app closing) → silently discarded.
- `ApplySelected` reached with a closed gate → status message, no write, logged at Information.

## Testing strategy

- **Core:** table-driven `ReviewGate.Plan`/`Evaluate` tests over every mode × size × spec
  combination. Tests for `ChangeSetSize` threshold edges, `ReviewInvalidation` (edit, deselect,
  new file, CRLF-only change), parser (fenced, malformed, extra fields), validator (each rule),
  `QuestionPicker` with a seeded `Random` (no repeats, remapped correct index, pool exhaustion),
  `LocalQuestionGenerator` per row of its table plus the too-little-material cases, and
  `ReviewPolicyFile` read/merge (missing, malformed → Required, unknown version, every merge rule).
- **Presentation:** `CodeReviewViewModel` with `FakeLlmRunner` canned question JSON and temp
  folders: AC-2, AC-3, AC-4, AC-6, AC-7, AC-7b, AC-8, AC-9, AC-11, AC-12 as unit tests. `TutorialViewModel` apply refused
  with a closed gate (R5.8). `TutorialStepViewModel` per-file gate (AC-10).
  `SpecWorkspaceViewModel.ApproveAsync` with enforcement (AC-5, R4.3). Settings downgrade
  confirmation. Mode Off makes zero runner calls (AC-1, NFR-4).
- **Avalonia render tests:** `CodeReviewView` in each item status and `ReviewQuestionControl`
  before and after an answer, via the headless screenshot setup.
- **Manual:** a real Claude CLI run in Super strict on a small change and on a 25-file change, to
  judge question quality.

## Risks

- **Question quality.** Weak or trivia questions make Super strict feel like busywork. Mitigation:
  the prompt rules in R3.5, three questions per file so a bad one is easy to skip past with a wrong
  answer, and the manual review task (T22). Revisit the prompt after real use.
- **Cost and latency.** Super strict adds one LLM call per batch of files. Mitigation: background
  generation as soon as proposals land, caching by content hash, batching.
- **Answer leakage.** The correct index sits in memory and the explanation is generated alongside
  it. Accepted, since this isn't a security boundary (non-goal).
- **Large-change loophole.** In Super strict, a large change skips per-file questions. That's the
  intended trade-off, bounded by R5.5 (no spec means no exemption), Required still ticking every
  file, and the always-quizzed spec documents.
- **Blocked files.** With the LLM down, a tiny change (e.g. one `}`) has no local question and
  blocks Apply. Accepted by decision 4. The fix is deselecting it, or Try again later.
- **Local questions are recognition, not understanding.** "Which line was added?" is weaker than an
  LLM question. They're a fallback only, and the record says which kind passed (R7.1).
