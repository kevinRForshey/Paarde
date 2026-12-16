# Implementation tasks — Enforced code review

Implements `requirements.md` using `design.md` (proposed Epic 37). Each task ends with the
requirements it covers. Each phase leaves the app building, tested and usable, and can ship on its
own. Mode Off must behave exactly as today after every phase.

## Phase A — Core review model

- [x] T1 `Paarde.Core/Review`: `ReviewMode`, `ReviewPolicy`, `ReviewInput`, `ChangeSetSize.Measure`
      / `IsLarge`; tests for selected-hunk counting and threshold edges. _(R1.2, R5.6)_
      _2026-12-09: Built (`Paarde.Core/Review/ReviewPolicy.cs`)._
- [x] T2 `ReviewItemKind`, `ReviewItemStatus`, `ReviewItemPlan`, `ReviewGate.Plan` over every mode ×
      size × spec combination in the design table (Required keeps per-file ticks on large changes);
      table-driven tests. _(R4.4, R5.1–R5.5)_
      _2026-12-09: Built. A row's state is one `ReviewItemProgress` record (ticked, answered, content hash), not a separate `ReviewItemStatus`._
- [x] T3 `ReviewItemState`, `ReviewGate.Evaluate` / `EvaluateFile` with blocking-reason text;
      tests. _(R2.6, R5.7)_
      _2026-12-09: Built, renamed: `ReviewItemProgress` replaces `ReviewItemState`, `ReviewGate.CanApplyFile` replaces `EvaluateFile`, and `Evaluate` returns a `ReviewGateResult`._
- [x] T4 `ReviewInvalidation.Apply` using `SpecContentHash`; tests for edit, hunk deselection, new
      file, removed file, CRLF-only change. _(R2.7, R6.1, R6.2)_
      _2026-12-09: Built as `ReviewGate.Reconcile` instead of a separate `ReviewInvalidation` class._
- [x] T5 `ReviewQuestion`, `ReviewQuestionParser` (fenced/unfenced JSON, malformed input),
      `ReviewQuestionValidator` (each rule in R3.8); tests. _(R3.1, R3.8)_
      _2026-12-09: Built (`Paarde.Core/Review/ReviewQuestion.cs`)._
- [x] T6 `QuestionPicker` with injected `Random`: random unasked pick, option shuffle with
      remapped correct index, exhaustion returns null; seeded tests. _(R3.4, R3.7, NFR-2)_
      _2026-12-09: Built._
- [x] T7 `Prompts/ReviewQuestionsV1.txt` and `ReviewQuestionPrompt.Build` with 60 KB batching and
      the large-file hunk-context fallback; tests for contents, batching and truncation. _(R3.2, R3.5, NFR-5)_
      _2026-12-09: Built (`Prompts/ReviewQuestionsV1.txt`, `ReviewQuestionPrompt`)._
- [x] T7a `RequirementIndex` keeps each ID's text (`TextOf`); existing traceability tests still pass.
      _(R3.11)_
      _2026-12-09: Built (`Traceability.cs`)._
- [x] T7b `LocalQuestionGenerator`: every row of the design table, candidate filtering, 3-distractor
      minimum, randomized options via injected `Random`; tests including the "nothing to ask" cases.
      _(R3.9–R3.11, NFR-2)_
      _2026-12-09: Built (`LocalQuestionGenerator`)._

## Phase B — Settings and policy

- [x] T8 `CodeReviewSettingsKeys`, `IReviewPolicyProvider` (reads settings, raises `PolicyChanged`);
      tests. _(R1.1–R1.3)_
      _2026-12-09: Built (`CodeReviewSettingsKeys`, `ReviewPolicyProvider`)._
- [x] T8a `ReviewPolicyFile` read (fail closed on malformed), write (atomic) and `Merge`;
      `IReviewPolicyProvider` gains `Repo`/`Effective`, re-reads on project change and file watch;
      tests. _(R1.6, R8.1, R8.2, R8.5, R8.6)_
      _2026-12-09: Built. The project watch covers only `.paarde/`, not the whole repo._
- [x] T9 `SettingsViewModel` Code review section: mode, thresholds clamped ≥ 1, commit trailer;
      downgrade confirmation via `IDialogService` with revert on cancel; options locked by the repo
      policy with the reason; **Create project policy from my settings**; tests. _(R1.1, R1.2, R1.4, R7.3, R8.3, R8.7)_
      _2026-12-09: Built as `CodeReviewSettingsViewModel`, shown in `SettingsViewModel.CodeReview`._
- [x] T10 Avalonia `SettingsView` Code review section, with accessible names. _(R1.1, NFR-4)_
      _2026-12-09: Built._

## Phase C — Question generation

- [x] T11 `RunKind.ReviewQuestions`. `ReviewQuestionService.GenerateAsync` through
      `LlmRunnerSelector` with no resumed session, a per-(path, hash) cache, failures as results
      not exceptions, local-question fallback per file, `Blocked` when none, and a recorded
      `RunSession`; tests with `FakeLlmRunner`. _(R3.2, R3.8–R3.12)_
      _2026-12-09: Built differently: there is no `RunKind.ReviewQuestions` and no separate `RunSession` per question run. Runs are counted in `ReviewRecord.QuestionRuns` on the Build session (R3.12 updated). The service takes `ReviewQuestionRequest`s, so spec documents and files share one path._
- [x] T12 `ReviewQuestionViewModel`: options, submit, correct/wrong feedback, redraw on wrong,
      regenerate on exhaustion, local-question note, blocked state, Try again replacing the pool;
      tests. _(R3.4, R3.6, R3.7, R3.9, R3.10)_
      _2026-12-09: Built._

## Phase D — Code review page (Build step)

- [x] T13 `ReviewItemViewModel` (guarded checkbox with reason, question, blocked state) and
      `CodeReviewViewModel` (planning, debounced invalidation on edits/selection/Refine/error-fix
      merges, background generation, progress, Next unreviewed, effective-policy changes); tests for
      AC-2, AC-3, AC-4, AC-6, AC-7, AC-7b, AC-8, AC-9, AC-11. _(R2.2–R2.5, R2.7, R3.3, R6.1–R6.4, R8.5)_
      _2026-12-09: Built._
- [x] T14 Gate on apply: `IReviewGateSource`. `TutorialViewModel.ApplySelectedCommand.CanExecute`
      and the early return in `ApplySelectedAsync`, plus `TutorialStepViewModel` per-file gate;
      tests that a closed gate never writes, including when invoked directly. _(R5.7, R5.8, AC-10)_
      _2026-12-09: Built._
- [x] T15 `BuildStepViewModel`: `ShowCodeReview`, footer disabled reason from the gate, and the
      Off path unchanged (zero runner calls); tests. _(R2.1, R2.6, NFR-4, AC-1)_
      _2026-12-09: Built._
- [x] T16 Spec check rows for large changes: resolve the active spec's documents from
      `SpecBuildContext`, watch them on disk, invalidate on change; tests. _(R5.4, R5.5, R6.3)_
      _2026-12-09: Built._
- [x] T17 Avalonia `CodeReviewView` (checkbox only in the selected file's panel) +
      `ReviewQuestionControl` (local note, blocked state) + **Show lines**. Keyboard: Space toggles,
      1–4 pick. Narrow-width layout. Render tests. _(R2.2–R2.5, R2.8, R3.6, R3.7, R3.9, R3.10, NFR-4)_
      _2026-12-09: Built. Render tests are in `Paarde.Avalonia.RenderTests/Flow/CodeReviewRenderTests.cs`; below 900 px the review stacks above the changes._

## Phase E — Spec approval questions

- [x] T18 `SpecApprovalCheckViewModel` and the `SpecWorkspaceViewModel.ApproveAsync` pre-check
      (in-memory passed hash, re-ask only when the document changed); tests for AC-5 and R4.3.
      _(R4.1–R4.3)_
      _2026-12-09: Built. Passed checks live in the `SpecApprovalChecks` singleton (in memory, keyed by path and content hash)._
- [x] T19 `SpecStepViewModel` headline/primary row for a pending check ("Answer to approve"); tests.
      _(R4.2)_
      _2026-12-09: Built. The primary is "Answer to approve", and it focuses the question._
- [x] T20 Avalonia `SpecStepView`: inline question in the phase view, plus the enforcement badge
      (with "by project" wording) and policy-problem InfoBar in the Spec and Build headers.
      _(R1.5, R4.2, R8.4, R8.6)_
      _2026-12-09: Built._

## Phase F — Record, history, commit

- [x] T21 `ReviewRecord` on `RunSession` (defaulted for old files), written after apply via
      `IRunSessionStore.Resave`. History summary line and "Review questions" run label. Commit
      trailer in `GitViewModel` when enabled locally or by the repo policy. Tests, including
      loading a pre-epic session file. _(R7.1–R7.3, R8.2)_
      _2026-12-09: Built. `IRunSessionStore.AttachReview` replaces `Resave`. There is no "Review questions" run label, since those runs aren't sessions (see T11)._

## Phase G — Verification and docs

- [ ] T22 Manual pass on Linux/Avalonia with the real Claude CLI: AC-1 to AC-12, plus a judgement
      of question quality (LLM and local) on a small change and a 25-file change. Note prompt fixes
      in this file.
      _2026-12-09: Not done yet: needs a manual pass with the real Claude CLI._
      _2026-12-10: Partly done, on Windows/WinUI only. The Linux/Avalonia pass is still open._
      - _ACs driven in the WinUI app with FlaUI and the real CLI 2.1.341 (questions always real;
        Build real for AC-1, scripted for the rest): AC-1, AC-2, AC-4 (a wrong answer showed "The
        answer was…" and a new question), AC-9 (local question answered; a `}`-only file stayed
        blocked with "No question yet" and Try again), AC-11 and AC-12 pass. AC-3, AC-5 to AC-8 and
        AC-10 rely on the VM tests only. In the flow, the Build step's tutorial panel never shows a
        file's step cards (`TutorialViewModel.Selected` follows Explorer's focused tab), so
        **Apply this change** can't be reached there with or without enforcement._
        _Fixed 2026-12-10: `Selected` was only ever read from Explorer's focused tab, and
        `ExplorerViewModel` is transient and only exists once the Explorer page has been opened.
        It now falls back to the file list's selection (Presentation, so Avalonia's flow too).
        Tests: `TutorialViewModelTests.Selected_*`, and W4's UI test now also checks that the step
        card's **Apply this change** follows the review gate (fails without the fix)._
      - _Question quality, LLM: a 3-file change (e3c41e2: 1 run, 9 questions) and a 24-file change
        (97980ed: 6 runs, 72 questions, none dropped, no fallback). Questions are about behaviour
        and intent, with plausible wrong options. One flaw: the correct option was the only longest
        one in 66% (small) and 76% (large) of questions, so "pick the longest" beat chance. Prompt
        fix in `ReviewQuestionsV1.txt` (all options alike in length, detail and structure): after
        the fix 33% and 43% (31/72), same run counts, none dropped._
      - _Question quality, local: line questions are fine, and the correct option is the longest
        about as often as chance (29–30%). Two gaps in the tasks questions, fixed in
        `LocalQuestionGenerator`. First, references wrapped onto the next line (`_(R1.1)_` on its own
        line, as this repo writes them) weren't read, so `specs/ide-workbench-shell/tasks.md` got no
        question at all. Second, the R3.11 "Which of these is a task in this list?" question for
        tasks without references wasn't implemented. Dated notes are excluded from the references.
        Tests: `TasksReadReferencesFromWrappedLines_ButNotFromNotes`,
        `TasksWithoutReferencesAskWhichIsATaskInTheList`._
- [x] T23 `ROADMAP.md` Epic 37 entry. ADR 0007, "Review questions are multiple choice and graded
      locally; LLM-generated with a local fallback; no ungraded path". `README.md` mention of the
      setting and of `.paarde/review-policy.json`.
      _2026-12-09: Built._

## Follow-up — WinUI (verify on Windows)

- [x] W1 `SettingsPage` Code review section, including policy-locked options and Create project
      policy. _(R1.1, R1.2, R1.4, R8.3, R8.7)_
      _2026-12-10: Built in `SettingsView.xaml`. The mode radios have no `GroupName`, so the view model alone decides which is checked (it reverts on a cancelled downgrade). Thresholds are `NumberBox`es written back from `ValueChanged`._
- [x] W2 `CodeReviewView` + `ReviewQuestionControl` equivalents. _(R2, R3)_
      _2026-12-10: Built in `Paarde.WinUI/Views/Review/`, hosted by `BuildStepView` beside the changes (above them below 900 px). Space ticks the selected row; 1–4 pick an answer and Enter submits._
- [x] W3 Spec step inline approval question and enforcement badge. _(R1.5, R4.2)_
      _2026-12-10: Built (`SpecApprovalCheckControl`). WinUI's Spec step has no phase view, so the question for the selected phase sits above the checklist; the policy-problem InfoBar is in the Spec and Build steps too._
- [x] W4 UI test in `Paarde.WinUI.UiTests`: Required mode blocks Apply until each file is ticked. _(AC-2)_
      _2026-12-10: Built (`CodeReviewTests`). A fake `claude.cmd` answers with one changed file, so no real CLI is needed. `CodeReviewSettingsTests` also checks W1's section._
