# Implementation tasks — Spec closed loop

Implements `requirements.md` using `design.md` (proposed Epic 41). Each task names the requirements it
covers. Each phase leaves the app building (0 warnings), tested and usable, and can ship on its own.
Phases A and B have no dependency on C or D.

## Phase A — Quality check

- [x] T1 `RequirementIndex`: record definition lines (`LineOf`) and all definitions including
  duplicates (`Definitions`); existing traceability tests still pass. _(R1.2, R1.3.1)_
  _2026-12-18: Done. `RequirementDefinition(Id, Line, Text)`, with 1-based lines._
- [x] T2 `SpecLint` core: `LintFinding`, `LintResult`, `ILintRule`, `LintContext`, ignore-comment
  pre-pass and `IgnoredCount`; tests for the same-line and line-above ignores. _(R1.2, R1.7)_
  _2026-12-18: Done (`Paarde.Core/Specs/SpecLint.cs`). Line 0 marks a whole-document finding, which
  has no line to jump to and can't be ignored per line._
- [x] T3 Requirements rules R1.3.1–R1.3.5 (vague-term set, whole-word matching, leaf-only scope);
  a table-driven test for each rule, including the no-false-positive cases. _(R1.3)_
  _2026-12-18: Done (`SpecLintRules.cs`). Vague terms are checked in every leaf definition, NFR and AC
  included, and quoted or code text is skipped. The templates have no `<…>` placeholders (their
  guidance is HTML comments, which aren't flagged), so R1.3.5 flags the sample requirement instead
  (`SpecTemplates.SampleRequirementTitle` / `SampleRequirementText`)._
- [x] T4 Tasks and design rules R1.4.1–R1.4.4 and R1.5 over `TraceabilityReport` / `SpecParser`;
  tests. A benchmark-style test checks a 2,000-line document in under 50 ms. _(R1.4, R1.5, NFR-2)_
  _2026-12-18: Done. R1.4.4 findings are document-level (line 0). About 19 ms for 2,000 lines, after
  `RequirementIndex.HasDefinedChildren` replaced the O(n²) leaf scan._
- [x] T5 `SpecLintViewModel` (debounce on `FakeTimeProvider`, summary text, go-to-line request) wired
  into `SpecPhaseViewModel`; Approve confirms on Errors; tests. _(R1.1, R1.6, R1.8)_
  _2026-12-18: Done. Debounces with the house `IUiTimer` pattern (`FakeUiTimer.Tick()` in tests) in
  place of `TimeProvider`. `SpecPhaseViewModel.Lint`, `ShowCheckPanel` and `GoToLineRequested`;
  `SpecWorkspaceViewModel.RequirementsIndex`._
- [x] T6 Avalonia Check panel under the phase editor, with the error marker on the phase chip;
  caret navigation; render test with no binding errors. _(R1.1, R1.2, R1.8, NFR-6)_
  _2026-12-18: Done. An `Expander` under the document or editor (open when there are findings) and a
  "✕ n errors" chip beside the status chip. `SpecEditorNavigation.FollowsPhase` on the editor TextBox
  selects the finding's line. Each row carries `GoToCommand` so its button needn't reach up the tree.
  Two checkpoints in `FlowPagesRenderTests`._

## Phase B — Change impact

- [x] T7 `SpecStatus`: optional `RequirementHashes`, `RequirementTexts`, and `[JsonExtensionData]`
  round-trip; tests that version-1 files read and unknown fields survive a rewrite. _(R3.1, NFR-3)_
  _2026-12-18: Done. `Unknown` is the `[JsonExtensionData]` bag. The requirement maps use
  `VerbatimKeysConverter`, because the file's camelCase key policy would write R1.1 as r1.1._
- [x] T8 `RequirementHashes.Compute` (whitespace-collapsed `TextOf`) and `RequirementDiff.Compare` /
  `AffectedTasks`, with ancestor/descendant matching; tests for change, add, remove, rewrap-only,
  and parent-only change. _(R3.2, R3.3)_
  _2026-12-18: Done. Hashes `RequirementIndex.FullTextOf` (the definition plus its wrapped lines),
  not `TextOf`, which holds only the first line, so re-wrapping isn't a change._
- [x] T9 Record hashes and texts on Requirements approval (`SpecPhaseViewModel` approve path); test.
  _(R3.1)_
  _2026-12-18: Done. Unapproving keeps the hashes, so re-approval compares with the last approved
  text._
- [x] T10 `IFlowSpecSource.AddTaskNotesAsync` and the dated Reopened note format; tests against
  `SpecEditor` / `SpecSerializer` round-trip. _(R3.7, R3.8)_
  _2026-12-18: Done. Each task's note names its own IDs, so the call is
  `ReopenTasksAsync(notesById)`, which unticks and adds the notes in one save, in place of
  `AddTaskNotesAsync(ids, note)`. `SpecEditor.AddNote`; `RequirementDiff.ReopenedNote`._
- [x] T11 `ChangeImpactViewModel`: rows, defaults, the three outcomes, and "Not planned yet"; tests.
  _(R3.4, R3.5)_
  _2026-12-18: Done. `IChangeImpactDialog` returns a `ChangeImpactOutcome`; `SpecWorkspaceViewModel`
  takes it and a `ReopenTasks` delegate as init properties (set by `SpecStepViewModel`, which reopens
  through the open task list). No dialog without recorded hashes or when nothing differs. With no
  task ticked the primary button reads "Approve"._
- [x] T12 **Requirement changed** chips on Tasks-page rows while requirements are unapproved,
  falling back to the phase banner without recorded hashes; tests. _(R3.6)_
  _2026-12-18: Done. `SpecWorkspaceViewModel.PendingRequirementChanges` / `TasksTouchedByChanges`,
  `SpecChecklistRow.ChangedRequirements`. The Tasks status text and Flow help name the changed IDs
  in place of "an earlier phase changed". The Trace view's chips wait for T20._
- [x] T13 Avalonia Impact dialog (old → new text, checkboxes, keyboard reachable); render test.
  _(R3.4, NFR-6)_
  _2026-12-18: Done. `ChangeImpactView` in a `ContentDialog` (`Services/ChangeImpactDialog`), widened to
  720 px so the button labels fit. Checkpoint "Spec step, change impact dialog" in
  `FlowPagesRenderTests`._

## Phase C — Trace

- [x] T14 `IdMentionScanner`: dictionary regex with boundaries, the `R1_2` alias in test files, the
  comment/string lexer by extension, and `IsTestPath`; tests including the `R10`/`GR1`/`R1.2`
  non-matches (AC-5). _(R2.3, R2.4)_
  _2026-12-18: Done. A sealed class: `IdMentionScanner.For(ids, specFolderName)` builds the regexes
  once for the whole project walk, and the static `Scan` from the design remains for one file. A line
  naming another spec's folder (`specs/other R1`) is skipped, so two specs' `R1`s don't mix. Markdown
  and unknown extensions count everywhere. Each ID is reported once per line._
- [x] T15 `TraceEntry`, `trace.json` serializer (sorted, relative `/` paths, `\n`); deterministic
  output test. _(R2.2, NFR-4)_
  _2026-12-18: Done (`TraceFile.cs`). Times are written in UTC, and writing no entries deletes the
  file. `SpecIdOrder` sorts IDs numerically (T2 before T10, R1.2 before R1.10)._
- [x] T16 `ITraceStore` / `TraceStore` hooked into apply, undo and revert-all; the `targetTasks` field
  on `PromptResultStore.SetResult`, set by the Build step; tests. _(R2.1, R2.2)_
  _2026-12-18: Done. The field is `BuildTarget(SpecFolder, TaskIds)`, carried on `PromptLaunchRequest`
  and `SetResult`. `ApplyOrchestrationService` takes an optional `ITraceStore` and records one apply per
  written batch, traced or not, so Undo always takes back the matching apply. Revert all removes only
  this session's entries. Line counts ignore the final newline. `PromptViewModel` keeps kind and target
  in one `_launch` field to stay under the 800-line limit._
- [x] T17 `IdMentionIndex`: git tracked files or a filtered walk, skip rules, cancellation, and
  background execution; tests on a temp folder. A test checks 20,000 small files in under 5 s.
  _(R2.6, NFR-2)_
  _2026-12-18: Done (`Presentation/Services/IdMentionIndex`). Git's list is `ls-files --cached --others
  --exclude-standard` (new `IGitService.ListFilesAsync`), so ignored files are skipped. The open spec's
  own folder is skipped too, since its documents define the IDs. Files are scanned in parallel with one
  shared scanner. A newer scan cancels the running one, and a cancelled scan keeps the last result.
  The 20,000-file test takes about 0.5 s here._
- [x] T18 `SpecTrace.Build` rows (tasks, files, mentions, filters); tests. _(R2.5, R2.8)_
  _2026-12-18: Done (`Core/Specs/SpecTrace.cs`). `Build` also takes the `TaskIdAssigner`, so trace
  entries can be matched by task ID, and the set of IDs changed since approval (R3), for the Changed
  filter. A row's mentions include its covering tasks' IDs, so a `// T7` comment traces to T7's
  requirements. Files are summed per path across applies. `RequirementIndex.AreRelated` is now shared
  with `RequirementDiff`._
- [x] T19 `TraceViewModel` (rebuild triggers, Rescan, open location, empty states for no IDs and for
  single-document specs); tests. _(R2.7, R2.9, NFR-5)_
  _2026-12-18: Done (`ViewModels/Flow/TraceViewModel.cs`). A DI singleton that `SpecStepViewModel`
  attaches to each spec it opens (`Trace`). It rebuilds when the workspace reloads, when
  `ITraceStore.Changed` names the open spec and when a scan finishes. It scans on attach, on Rescan and
  when the coordinator moves to the Test step. The scan looks for requirement IDs and the tasks' own
  IDs, not the `#n` stand-ins. Locations open through `IWorkbenchDocuments.OpenFile`. Filter chips
  show counts, and expanded rows stay open across rebuilds._
- [x] T20 Avalonia Trace tab in the Spec step (table, expanders, filter chips); render test.
  _(R2.7, R2.8, NFR-6, NFR-7)_
  _2026-12-18: Done (`Views/TraceView`). Trace is a fourth segment in the phase bar, after Tasks;
  `SpecWorkspaceViewModel.IsTraceShown` swaps the phase page for the trace, and picking a phase swaps
  back. Each row is an `Expander` with its tasks (ID and display title), changed files, and code and
  test mentions; every location is a button that opens the file at the line. The filters are radio
  buttons with counts. Automatic scans now replace a running scan, and the Rescan button still waits
  for one. Checkpoints "Spec step, trace" and "Spec step, back from trace" in `FlowPagesRenderTests`,
  and the 1000 px checkpoint now checks four tabs for clipping._

## Phase D — Verify & close

- [x] T21 `TestViewModel.LastCheckRun` (time, passed, counts), raised after each run; tests. _(R4.2,
  R4.3)_
  _2026-12-18: Done. `CheckRunSummary(At, Passed, PassedCount, Total)` lives in `Core/Specs`, so
  `VerificationPlan` can take it. The time comes from an optional `TimeProvider`, the clock
  `TraceStore` uses for apply times, so the two can be compared. A cancelled or stopped run counts as
  not passed._
- [x] T22 `VerificationPlan.Build` (precedence, Tested rule, AC items, the synthetic Spec item) and
  `CloseBlockedReason`; table-driven tests. _(R4.2, R4.6, R4.7, R4.10)_
  _2026-12-18: Done (`Core/Specs/VerificationPlan.cs`). `Build` also takes the project's mentions,
  because trace rows cover only R leaves and `AC-` items can be Tested too. Only a test mention of the
  item or a deeper ID counts: a parent's or a task's doesn't. An item that tests mention but that isn't
  Tested yet says why in `Detail` (no run, failed run, or code changed since). An Unsure verdict stays
  None but keeps its reason. `CloseBlockedReason` takes optional exception notes, and a user's Not met
  note counts as one._
- [x] T23 `Prompts/VerifySpecV1.txt`, `VerifyPrompt.Build` (60 KB budget), and
  `VerifyResponseParser` with validation; tests. _(R4.4, R4.5)_
  _2026-12-18: Done. `VerifyPrompt.FilesFor` picks the files to read: those the items' tasks changed
  (newest first), then code and then tests that mention them, each with its mention lines. `Build`
  shows files whole until the budget runs short, then only the lines around the mentions, and names
  any file it left out so the agent answers "unsure" rather than "not met". The parser drops unknown
  IDs and verdicts, repeated IDs, and absolute or `..`-escaping references. An answer with no JSON,
  no `items`, or no usable verdict fails with an error._
- [x] T24 `spec.json` verification block, `VerificationMarkdown.Render` (deterministic), and
  `SpecCloseService`; `GateResult.Closure` with reopen detection; tests. _(R4.7, R4.8, R4.9, NFR-4)_
  _2026-12-18: Done (`Core/Specs/SpecClose.cs`). `SpecStatus.Verification` holds `closedAt`,
  `verdict`, `requirementsSha256`, `userVerdicts` and the exception notes (`exceptions`), and keeps
  unknown fields. Verdict maps keep their IDs as written through a generic `VerbatimKeysConverter<T>`.
  A quick spec has no requirements.md, so its close hashes tasks.md, and ticking a box doesn't
  reopen it. `SpecCloseService` is a static class in Core, next to `SpecStatusFile`, with
  `SetUserVerdict` for T25. Times in `verification.md` are UTC._
- [x] T25 `VerifySpecViewModel`: visibility and open-task warning, agent run as `RunKind.Verify` in
  History, sign-off and not-met with note, Close and Close with exceptions; tests. _(R4.1, R4.4, R4.6,
  R4.7)_
  _2026-12-18: Done. `VerifySpecViewModel` is a singleton fed by `TraceViewModel` (new `Rebuilt` event)
  and hosted as `TestViewModel.Verify`, which passes `LastCheckRun` on. `LlmVerifyAgent` runs a fresh
  CLI run and records it with the new `IRunSessionStore.RecordStandaloneRun`, so the Build session
  stays active; History labels it "Verify". The Close dialog is `ICloseSpecDialog` (Avalonia in T27).
  Agent verdicts last for the session; user verdicts are in `spec.json`._
- [x] T26 **Done ✓** and **Reopened** in the spec list, the rail and the Spec step banner; tests.
  _(R4.7, R4.9)_
  _2026-12-18: Done. `FlowGuidance.ClosureLabel` names the closure; `SpecPickerOption.Summarize` and
  `SpecRailText` show it in place of the phases (or prefix "Reopened · "). The workspace exposes the
  banner's title and text, shown as a Success or Warning `InfoBar` above the phase card. All refresh
  through the workspace's `Changed` event, which a close's `Reload` raises._
- [x] T27 Avalonia Verify card and Close dialog; render test with every evidence kind. _(R4.1, R4.2,
  NFR-6)_
  _2026-12-18: Done. `VerifySpecView` is the card, hosted on the Test step through a `ContentControl`
  so its bindings never see the `TestViewModel` (binding `DataContext` directly raised a cast error
  on first layout). Each row's ⋯ flyout takes an optional note and offers Sign off, Mark not met and
  Clear. `CloseSpecDialog` lists the open items with a note box each and enables its button once
  every note is filled. The render walk drives a card over a canned agent through all six evidence
  kinds and then the dialog._

## Phase E — Finish

- [x] T28 End-to-end acceptance pass for AC-1 … AC-10 in the running app; record results here.
  _2026-12-18: Done headless: this machine can't drive the desktop app (Wayland, no input or
  screenshot tools), so each AC runs as a scenario in `SpecClosedLoopAcceptanceTests` over a temp
  project with the real lint, trace store, mention scan, impact approval, verify and close (only the
  dialogs and the agent are faked), and the render walk covers the UI half. All 10 pass._

  | AC | Result | Scenario · UI coverage |
  |----|--------|------------------------|
  | AC-1 | Pass | Error R1.3.1 + Warning R1.3.3; Go to → line 11 (the second R2); Approve asks. · "Spec step, check finds an error", "go to a finding" |
  | AC-2 | Pass | Ignore comment → "No problems found · 1 ignored". |
  | AC-3 | Pass | `_(R9)_` → Error R1.4.1; R1.3 → Warning R1.4.4 and the only row under No tasks. |
  | AC-4 | Pass | 2 files for T2 in `trace.json`, R1.2 shows "2 files"; Undo → none ("0 files"). · "Spec step, trace" |
  | AC-5 | Pass | `R1_2_RejectsEmptyInput` in `Todo.Tests` → R1.2 "1 test"; `"R10"` isn't a mention. |
  | AC-6 | Pass | Impact lists R1.2 old → new and T2 only; reopen unticks T2 with the dated note; T3 stays done. · "Spec step, change impact dialog" |
  | AC-7 | Pass | Every item (R leaves and AC-1) Tested; Close writes `verification.md`; Done ✓ in the picker and the rail. |
  | AC-8 | Pass | AC-1 at No evidence blocks Close ("AC-1 isn't verified yet."); sign-off with a note enables it. · "Test step, verify the spec" |
  | AC-9 | Pass | Edit after close → Reopened banner; the picker no longer says Done. |
  | AC-10 | Pass | Only Warning R1.3.5 (TBD); Trace shows the R2.9 text; one "Spec" item closes by sign-off. |

  - [x] Click through AC-1 … AC-10 in the desktop app (Kevin).
    _2026-12-18: Dropped at Kevin's request; the headless scenarios above stand as the pass._
- [x] T29 README and `ARCHITECTURE.md` sections, README screenshots (Check panel, Trace, Verify), and
  the Epic 41 entry in `ROADMAP.md`.
  _2026-12-18: `ARCHITECTURE.md` ("Closing the loop") and the Epic 41 entry are written. The README
  section and screenshots are waiting on the README and `docs/images` work that's still uncommitted._
  _2026-12-18: Done. README sections for the Check panel, change impact, Trace and Verify & close;
  `ReadmeScreenshots` takes `spec-check`, `spec-trace` and `verify`. The Trace row's text now
  trims instead of running into the Tasks column._
- [x] T30 Dogfood: run Verify on this spec and commit its `verification.md`.
