# Design — Spec closed loop

Implements `requirements.md` (proposed Epic 41). Draft, 2026-12-17. Not yet reviewed or approved.

## Overview

Four features share one model: the spec's **ID graph** (requirements, ACs and tasks, from
`RequirementIndex` and `TraceabilityReport`), extended with **evidence**:

```
            RequirementIndex ──► SpecLint (R1)              pure, Core
                    │
 tasks.md ─► TraceabilityReport ──┐
 trace.json (applies)  ───────────┼─► SpecTrace (R2) ──► VerificationPlan (R4)
 IdMentionScanner (code/tests) ───┘        ▲                  │
 spec.json requirementHashes ─► RequirementDiff (R3) ─────────┘
```

Everything in the box is pure Core code over strings and records, tested without I/O. Presentation
adds view models and the stores that read and write the spec folder. Avalonia adds three views (the
Check panel, the Trace tab, the Verify card) and two dialogs (Impact, Close).

**Spec kinds.** `SpecKind.SingleDocument` has no folder, so it gets the Check panel only. Trace and
Verify say "Move this spec into a folder to trace and verify it". `Quick` specs get all three (R4.10).

## Core — `Paarde.Core/Specs/`

### Quality check (R1)

```csharp
public enum LintSeverity { Warning, Error }
public sealed record LintFinding(string RuleId, LintSeverity Severity, int Line, string Message);
public sealed record LintResult(IReadOnlyList<LintFinding> Findings, int IgnoredCount)
{
    public int ErrorCount { get; }  public int WarningCount { get; }
}

public static class SpecLint
{
    public static LintResult Check(SpecPhase phase, string text, RequirementIndex? requirements = null);
}
```

- Each rule is a small `ILintRule` (`IEnumerable<LintFinding> Run(LintContext)`). `LintContext`
  holds the lines, the parsed `RequirementIndex` / `SpecDocument`, and the requirements index for
  task rules. The rules sit in one file per document type, so adding one is a one-class change.
- **Line numbers.** `RequirementIndex` doesn't keep positions. `RequirementIndex.Parse` gains an
  internal overload that records each definition's line (`LineOf(id)`). The duplicate rule (R1.3.1)
  needs *every* definition, so the parser also exposes `Definitions` (ID, line) including duplicates.
  `SpecParser` already keeps task line numbers.
- **Vague terms** (R1.3.3) are a static `FrozenSet<string>` matched with a whole-word, case-insensitive
  regex, applied only to leaf requirement text (not headings, context or goals), so prose sections
  don't trigger it.
- **Ignore comments** (R1.7): a pre-pass collects `<!-- paarde-ignore: ID[, ID] -->` per line. A
  finding is suppressed if its rule is listed on its line or the line above, and suppressed findings
  are counted in `IgnoredCount`.

### Requirement hashes and diff (R3)

```csharp
public static class RequirementHashes
{
    public static IReadOnlyDictionary<string, string> Compute(RequirementIndex index); // id → sha256
}

public sealed record RequirementChange(string Id, RequirementChangeKind Kind, string? OldText, string? NewText);
public enum RequirementChangeKind { Changed, Added, Removed }

public static class RequirementDiff
{
    public static IReadOnlyList<RequirementChange> Compare(
        IReadOnlyDictionary<string, string> recordedHashes,
        IReadOnlyDictionary<string, string>? recordedTexts,   // for old text in the dialog
        RequirementIndex current);

    // R3.3: done tasks referencing a changed/removed ID or its ancestor/descendant.
    public static IReadOnlyList<AffectedTask> AffectedTasks(
        IReadOnlyList<RequirementChange> changes, TraceabilityReport report);
}
```

- The text hashed is `TextOf(id)` with whitespace collapsed, so re-wrapping a paragraph isn't a
  change. `TextOf` is the ID's own text, which gives R3.2's "parent text change doesn't touch
  children".
- **Old text** for the Impact dialog: the hash alone can't show it. `spec.json` therefore stores
  `requirementTexts` next to `requirementHashes`. This is small (one line per ID) and also lets
  `verification.md` quote what was verified. When the texts are missing (hand-edited file), the
  dialog shows "(previous text not recorded)".
- Ancestor and descendant matching reuses `RequirementIndex.SelfAndAncestors` / `ParentOf`.

### Trace (R2)

```csharp
public sealed record TraceEntry(string TaskId, string Path, int Added, int Removed,
                                DateTimeOffset At, string ApplyId);
public sealed record IdMention(string Id, string Path, int Line, bool IsTest);

public static class IdMentionScanner
{
    // Pure: one file's text → mentions. The file walk lives in Presentation (I/O).
    public static IEnumerable<IdMention> Scan(string relativePath, string text,
                                              IReadOnlySet<string> ids, string specFolderName);
    public static bool IsTestPath(string relativePath);
}

public sealed class SpecTrace
{
    public static SpecTrace Build(RequirementIndex index, TraceabilityReport report,
                                  IReadOnlyList<TraceEntry> entries, IReadOnlyList<IdMention> mentions);
    public IReadOnlyList<RequirementTraceRow> Rows { get; }  // one per leaf (R2.7)
}
```

- **Token matching** (R2.4): a regex built from the spec's ID set, longest first, with
  `(?<![\w.])ID(?![\w]|\.\d)` boundaries, so `R1` doesn't match `R10`, `R1.2` or `GR1`. Test names
  can't contain dots, so `R1_2` is also accepted as an alias of `R1.2` in test files only (AC-5).
- **Comment and string detection** (R2.4) is a light per-language lexer for `//`, `/* */`, `#`, `--`,
  `<!-- -->` and quoted strings, chosen by file extension, with "anywhere" as the fallback for unknown
  extensions. It doesn't need to be exact: a false positive just shows an extra mention.
- **`trace.json`** format (NFR-4): `{"version":1,"entries":[…]}`, sorted by task ID, then path, then
  time. Paths are relative to the project root with `/` separators.

### Verification (R4)

```csharp
public enum EvidenceKind { None, Tested, AgentMet, AgentNotMet, SignedOff, UserNotMet }
public sealed record VerificationItem(string Id, string Text, EvidenceKind Evidence, string? Detail,
                                      IReadOnlyList<string> References);

public static class VerificationPlan
{
    public static IReadOnlyList<VerificationItem> Build(
        RequirementIndex index, SpecTrace trace, CheckRunSummary? lastChecks,
        IReadOnlyDictionary<string, AgentVerdict> agent, IReadOnlyDictionary<string, UserVerdict> user);

    public static string? CloseBlockedReason(IReadOnlyList<VerificationItem> items, bool withExceptions);
}

public static class VerificationMarkdown { public static string Render(VerificationRecord record); }
public static class VerifyPrompt { public static string Build(...); }   // Prompts/VerifySpecV1.txt
public static class VerifyResponseParser { ... }                        // fenced/unfenced JSON, validation (R4.5)
```

- Precedence (R4.6): user verdict > Tested > agent verdict > None.
- **Tested** (R4.2) needs `lastChecks.Passed && lastChecks.At > newest trace entry for the item` and
  at least one `IsTest` mention of the item or a descendant. With no trace entries, a passing run with
  a test mention is enough.
- Items: every leaf requirement plus every `AC-` ID. With neither, a single synthetic `Spec` item
  (AC-10).
- `VerifyPrompt` follows the `ReviewQuestionPrompt` pattern: the 60 KB budget, file contents for traced
  files first, then hunk context.

### `spec.json` (NFR-3)

`SpecStatus` gains optional members. `Version` stays **1**, because every addition is optional and
older readers ignore it.

```json
{
  "version": 1, "kind": "full",
  "phases": { "requirements": { "approvedAt": "…", "sha256": "…" }, … },
  "requirementHashes": { "R1.1": "…", "R1.2": "…" },
  "requirementTexts":  { "R1.1": "…", "R1.2": "…" },
  "verification": { "closedAt": "…", "verdict": "done", "requirementsSha256": "…",
                    "userVerdicts": { "R3.2": { "met": true, "note": "Checked by hand" } } }
}
```

`SpecStatusFile.Read` keeps unknown properties (a `[JsonExtensionData]` dictionary) so that writing
never drops fields from a newer Paarde (NFR-3). User verdicts persist in `spec.json`, so sign-offs
survive a restart and are visible to teammates. Agent verdicts persist only in the run session and in
`verification.md`.

## Presentation

| Piece | Responsibility |
|---|---|
| `SpecLintViewModel` | Debounced (500 ms, `TimeProvider`-driven for tests) `SpecLint.Check` over the phase editor text; `Findings`, `Summary`, `GoToFindingCommand` (raises a navigation request the editor handles). One per `SpecPhaseViewModel`. |
| `SpecPhaseViewModel` (change) | Hosts `Lint`; the Approve path asks `IDialogService` to confirm when `Lint.ErrorCount > 0` (R1.6); a Requirements approval goes through `ChangeImpactViewModel` first (R3.4). |
| `ChangeImpactViewModel` | Built from `RequirementDiff`; rows with `IsSelected`; `ReopenAndApprove` / `ApproveOnly` / `Cancel`. Reopen calls `IFlowSpecSource.MarkTasksOpenAsync` and a new `AddTaskNotesAsync(ids, note)`. |
| `ITraceStore` / `TraceStore` | Reads and writes `trace.json`; `RecordApply(applyId, taskIds, files)`, `RemoveApply(applyId)`, `Clear(sessionApplyIds)`. Hooked where `IApplyHistoryStore.RecordBatch` / undo / revert-all are called. |
| `IIdMentionIndex` / `IdMentionIndex` | Background project walk (`IGitService` tracked files when it's a git repo, else a filtered directory walk), feeding `IdMentionScanner`; cancellable; `ScanAsync`, `Mentions`, `ScanCompleted` event. |
| `TraceViewModel` | The Spec step's Trace tab: `Rows`, `Filter`, `RescanCommand`, `OpenLocationCommand`. Rebuilds on spec save, trace change or scan completion. |
| `VerifySpecViewModel` | The Test step's Verify card: `Items`, `AskAgentCommand` (a new `RunKind.Verify`), `SignOffCommand` / `MarkNotMetCommand` with note, `CloseCommand`, `CloseWithExceptionsCommand`, `CloseBlockedReason`. Reads the last check run from `TestViewModel` (a new `LastCheckRun` record: time, passed, counts). |
| `SpecCloseService` | Writes `verification.md` and the `spec.json` verification block. Reopen detection (R4.9) is part of `SpecGate.Evaluate`: `GateResult` gains `Closure` (`Open` / `Done` / `DoneWithExceptions` / `Reopened`). |

**Which task a Build run was for** (R2.1): the Build step already knows the task it built a prompt for
(`FlowPrompts` writes its ID into the prompt). `PromptResultStore.SetResult` gains an optional
`targetTasks` list next to `completedTasks`, and the apply hook uses `targetTasks ∪ confirmed
completedTasks`. Free-form runs with no spec task record nothing.

## Avalonia

- **Check panel**: a collapsible strip under each phase editor (`SpecPhaseView`). Rows show the
  severity icon, text and the "Line n" link, with the summary in the header. It reuses the
  `StatusChipKind` colours, with an icon and text so it never depends on colour alone (NFR-6).
- **Trace tab**: a `TabStrip` item next to the phase pages in the Spec step. It shows a `DataGrid`-free
  `ItemsControl` table (matching the History page style) with an expandable row template and filter
  chips at the top.
- **Impact dialog** and **Close dialog**: `ContentDialog` (FluentAvalonia), as the existing
  confirmations do.
- **Verify card**: in the Test step under the completion-claims card. Each item row has an evidence
  chip, a detail line, and a ⋯ menu (Sign off…, Mark not met…, Clear). The footer has Ask the agent /
  Close spec.
- Render tests (headless, `FlowRenderSession`): each new view at 1100×760 with no binding errors, and
  the Verify card with every evidence kind.

## Decisions

1. **`trace.json` in the spec folder, not app data.** Traces are part of the spec's history and must
   reach teammates (Goal 5). It's the cost of one more committed file. The alternative, git notes,
   is invisible in PRs.
2. **Verification isn't a fourth `SpecPhase`.** Phases are documents the user writes and approves.
   Verification is derived evidence. Making it a phase would add a step to the rail (against NFR-7)
   and to every `SpecGate` switch.
3. **Lint never hard-blocks.** A deterministic linter has false positives. Confirmation on Errors plus
   per-line ignores keeps it trustworthy without trapping users.
4. **Per-requirement hashes are recorded at approval, not at task completion.** Approval is the
   moment the user commits to a text. Recording at tick time would make impact depend on tick order.
5. **"Tested" is coarse on purpose.** Per-test results would need a parser for each test framework.
   A test that names the ID, plus a green run after the code changed, is a strong, cheap signal, and
   the UI states its basis (R4.3).

## Risks

- **Scan cost on big repos**: bounded by NFR-2 limits, git's tracked list, and the 1 MB cap. If it's
  still slow, a later task can keep a per-file mtime cache.
- **ID collisions with ordinary text** (`T1`, `R2` in unrelated code): reduced by comment/string-only
  matching for bare IDs and by the spec's own dictionary. The remaining noise is visible and harmless.
- **`trace.json` merge conflicts** when two branches build the same spec: stable sorting keeps
  conflicts textual and line-local.
