# Implementation tasks — Guided flow

> **Status (2026-12-08):** built, then reshaped by Epic 36 (`specs/sdd-workflow/`). Each task below says what was built,
> what replaced it, or what is still open.

Depends on Epic 33 (`specs/spec-working-set/tasks.md`) and Epic 34
(`specs/spec-driven-flow/tasks.md`). Each task references the requirement(s) it satisfies.

## Sequencing across Epics 33–35

Epics 34 and 35 overlap: Epic 34's flow bar, primary buttons and ToDo verify banner are replaced
here. To avoid building them twice, work in this order:

1. **Epic 33** as planned: T6–T24 (working list, Specs page, New Spec, spec editor).
2. **Epic 34 core and Implement page:** T1–T7, T10, T10a. In T7, build the verify-mode state in
   `SpecTodoViewModel`, but **not** the verify banner UI. Skip Epic 34's T8 "Build & test after
   apply" toggle (keep only Auto-send) and T9's `FlowBarViewModel`.
3. **Epic 35 Phase A** (flow chrome, nav, Home). This replaces Epic 34 T9's flow bar and the
   primary buttons in T11/T12.
4. **Epic 34 T11/T12** (front-end ToDo buttons, badges, note editor). Primary buttons go in the
   Epic 35 footer, not the command bar.
5. **Epic 35 Phases B–F.**
6. **Combined verification:** Epic 34 T13–T15 and Epic 35 Phase G.

Each Epic 35 phase leaves the app working and can ship on its own.

## Status: first vertical slice (2026-12-05, Avalonia)

The flow runs end to end on the existing pages: Home (Folder) → ToDo (Spec) → Compose and Review
(Implement) → Test → Git. Every step has a rail on top and a Back / Next footer, and the footer's
primary button is always the logical next action. Adapters (`ViewModels/Flow/FlowPageAdapters.cs`)
make the existing pages flow steps without changing their constructors.

- **Done:** T3; T8; T9 except Detect and Re-run failed; T10, with the deferral flag on
  `TutorialViewModel`, not `IFlowContext`; T11 except the palette entries; T15 without findings;
  T21 to T23; T24 for Avalonia only; T25 except the auth guidance link; T28 without the timeline
  summary.
- **Partial:**
  - T1: no `FlowNavigationParameter`. The entry reason comes from
    `IFlowCoordinator.EntryReasonFor(pageKey)`.
  - T2: keys exist, but there's no Settings ▸ Flow UI yet. The defaults apply.
  - T4: Test and Git nav items and icons are added, but the Flow / Tools groups and the
    single-XAML refactor aren't done.
  - T5: no slide transitions and no status-bar chip.
  - T13 and T14: `FlowOutcomeEvaluator` and the fix prompt (`FlowPrompts.Fix`) are done, but not
    `Finding` or `ImplementationRequest`.
- **Not started:** T6, T7 (the Resume card), T12, T16 to T20, T26, T27 (persistence), and T29
  to T32.
- **Keys:** Ctrl+Alt+Right is Next Step, which only fires navigation-only primaries. Ctrl+Alt+Left
  is Back.

## Phase A: Flow chrome and navigation

- [x] T1 Core: `FlowStep`, `StepState`. Presentation: coordinator `CurrentStep`,
  `GetStepState`/`GetBlockedReason`, `GoTo(step, reason)`, `CompleteStep`, plus
  `FlowNavigationParameter` and `FlowEntryReason`. Migrate Epic 34's `SpecFlowSession.Step`.
  Tests for the gating table. _(R1.1, R2.2)_
  _2026-12-08: Built._
- [ ] T2 `FlowSettingsKeys` with the Settings ▸ Flow section (Auto-advance, Run checks on arrival,
  check timeout, keep going, additional checks list editor, branch pattern, Auto-send moved
  here). The Auto-advance default comes from the interface mode. Tests. _(R1.4, R2.6, R5.1–R5.3)_
  _2026-12-08: Partly built: the keys and defaults exist (`FlowSettingsKeys`), but there's no Settings ▸ Flow section yet._
- [x] T3 `IFlowStepPage`; `FlowRailViewModel` (steps, loop marker, context strip, auto-advance
  InfoBar and Undo); `FlowFooterViewModel` (Back, primary, status; Next Step fires only
  navigation-only primaries). Implemented by `MainViewModel`, `SpecsViewModel`,
  `SpecTodoViewModel` and `ImplementViewModel`. Move Epic 34's primary-button logic here. Tests.
  _(R2.1–R2.4, R2.6)_
  _2026-12-08: Built._
- [x] T4 Nav: Flow / Tools groups in both modes, the same XAML in both shells, delete
  `InsertFlowWizardMenuItemsIfNeededAsync`, Home shown in both modes, startup page per mode.
  `NavIcons.Test` / `NavIcons.Git` (regenerate the subset, update `.codepoints`,
  `NavIconsTests`). Palette entries Flow: Next/Previous Step and their key bindings. Update the
  WinUI nav-order UI tests. _(R1.2–R1.4, R2.4)_
  _2026-12-08: Superseded: interface modes were removed and the tools moved to a Tools menu (Epic 36 T23, T26)._
- [x] T5 Avalonia:
  - `FlowRail` and `FlowFooter` controls hosted in `ShellView` around the frame (visible for
    `IFlowStepPage` pages);
  - `PageSlide` transitions by step direction, respecting reduce-motion;
  - status-bar flow chip.
  _2026-12-08: Built._

  _(R2.1–R2.3, R2.5, R2.7, NFR-4)_
- [x] T6 WinUI: same as T5 (`SlideNavigationTransitionInfo`, `UISettings.AnimationsEnabled`).
  _(R2.1–R2.3, R2.5, R2.7, NFR-4)_
  _2026-12-08: Built (WinUI, not verified on Windows; see T32)._
- [x] T7 Home as the Folder step: Resume card (from the persisted session, R7, stubbed until T27),
  footer primary, `CompleteStep(Folder)` on open. Both front ends. Tests. _(R3)_
  _2026-12-08: Built differently: startup reopens the saved project at the Spec step (`FlowCoordinator.ResumeAsync`, Epic 36 T24); no Resume card._

## Phase B: Test page — checks

- [x] T8 Core: `FlowCheck`, `CheckRunResult`, `CheckState`, `FailureExcerpt` (tests: tail plus
  keyword lines, dedupe, 8 KB cap). _(R5.1)_
  _2026-12-08: Built (`FlowCheck`, `FailureExcerpt`)._
- [x] T9 `TestViewModel` checks section:
  - load order, run in sequence, stop on failure / keep going, cancel, timeout, Re-run failed;
  - `CheckRowViewModel`;
  - empty state with Configure / **Detect** (`IRunConfigurationDetector` and confirm).
  _2026-12-08: Built._

  Tests. _(R5.1, R5.2, R5.3a)_
- [x] T10 `IFlowContext` and the `TutorialViewModel` change: skip the post-apply build/test while
  a flow request is active, and the coordinator does `GoTo(Test, AfterApply)` (run on arrival).
  Tests, including "checks never run twice" and "the non-flow path is unchanged". _(R5.3)_
  _2026-12-08: Built as `TutorialViewModel.DeferPostApplyChecksToFlow`._
- [x] T11 Test page registration (`PageService`, DI, nav item, **Go to Test** / **Test: Run
  Checks** palette entries). Avalonia and WinUI `TestView`: Checks section with expandable live
  output. _(R5.1, R5.2, NFR-4)_
  _2026-12-08: Built._

## Phase C: Test page — verify, findings, outcome, loop

- [x] T12 `TestViewModel.Verification`: filtered This run view over `SpecTodoViewModel`'s verify
  state, plus Accept / Discard Claims / Needs More Work. Extract the shared ToDo item template in
  both front ends. Epic 34's verify banner content lives here. ToDo keeps its badges and filter.
  _(R5.4)_
  _2026-12-08: Built differently: the Test step's confirm-to-tick list (`CompletionClaimsViewModel`, Epic 36 T21)._
- [x] T13 Core: `Finding`, `FindingKind`, `FlowFindings` builder; `FlowOutcomeEvaluator`
  (table-driven tests for every row of R5.5, including "same item needed more work 2 runs in a
  row"). _(R5.4a, R5.5, R5.8)_
  _2026-12-08: Built as `FlowOutcomeEvaluator` / `OutcomeRecommendation`._
- [x] T14 `ImplementationRequest.CheckFailures` with caps; prompt builder "checks failed"
  section. Tests. _(R5.7)_
  _2026-12-08: Built: failed checks' excerpts go into the fix request._
- [x] T15 Outcome card: recommendation, reason, the four actions, the "Commit anyway?" confirm,
  the footer primary (Accept until claims are resolved), and the per-finding "spec problem"
  toggle. Fix & re-implement / Next run build the request through the coordinator. Tests.
  _(R5.5, R5.6, R5.8)_
  _2026-12-08: Built._
- [x] T16 Timeline: `SpecFlowSession.Timeline`, entries appended on apply / checks / accept, row →
  History with the session selected (add the History navigation parameter if it's missing).
  Both front ends. Tests. _(R5.9)_
  _2026-12-08: Built in a simpler form: `TestViewModel.Timeline`, without the History link._

## Phase D: Spec step — next actions, findings, agent authoring

- [x] T17 `SpecsViewModel.NextActions` ("What's next?" card, ordering by state) and the footer
  primary for the Spec step. Both front ends. Tests. _(R4.1, R4.6)_
  _2026-12-08: Superseded by the Requirements → Design → Tasks phases (Epic 36)._
- [x] T18 `ImplementationRequest.Kind = SpecAuthoring`; `PresetSpecAuthorV1.txt`; prompt
  builder for new and revise. Review's `ExpectedRoot`: outside files unselected and badged.
  After apply: add to the working list / reload, activate `tasks.md`, `SpecRevision` timeline
  entry, `GoTo(Spec)`. Tests. _(R4.2–R4.4)_
  _2026-12-08: Built differently: `SpecPrompts` Draft / Revise per phase (Epic 36 T16)._
- [x] T19 New Spec panel **Draft with agent**; **Revise with agent** action (instruction box,
  findings included). Both front ends. _(R4.2, R4.3)_
  _2026-12-08: Built as Draft and Revise on each phase (Epic 36)._
- [x] T20 `FindingsPanelViewModel` (shown on `FlowEntryReason.Rework`): Copy, **Add as task**
  with the parent picker, through `SpecEditor.AddItem` and a conflict-checked save. Both front
  ends. Tests. _(R4.5)_
  _2026-12-08: Not built. Superseded: Test's "back to the spec" round._

## Phase E: Git page — status, diff, stage, branch, commit

- [x] T21 Core:
  - `IGitCli` / `GitCli` (ArgumentList, stdin, env, timeouts, stderr capture);
  - `GitStatusV2Parser` with fixture tests;
  - `IGitService` / `GitService` (availability, state, HEAD content, stage / unstage including
    the no-HEAD case, staged stat, init, branch with `check-ref-format`, commit via stdin,
    default branch);
  - `GitServiceArgumentsTests` with the NFR-3 guard;
  - `GitServiceIntegrationTests` against a temp repo (skipped if there's no git).
  _2026-12-08: Built._

  _(R6.1–R6.6, NFR-2, NFR-3)_
- [x] T22 Core: `CommitMessageTemplate.Build` / `.BranchName` (`{slug}`, `{date}`, `{run}`,
  validation, `-2` suffix). `PresetCommitMessageV1.txt` and its `{subject, body}` reply parser.
  Tests. _(R6.4, R6.5)_
  _2026-12-08: Built._
- [x] T23 `GitViewModel`:
  - refresh (on navigation, after operations, debounced watcher while visible), flow vs. other
    grouping, initial staging once, stage/unstage;
  - selected-file diff through `DiffBuilder`;
  - branch suggestion and create;
  - message template and Draft with agent;
  - commit (hook output, failure keeps the message), merge/rebase-in-progress banner;
  - non-repo (Init) and no-git states;
  - footer primary.
  _2026-12-08: Built._

  Tests. _(R6.1–R6.6, R6.10)_
- [x] T24 Avalonia and WinUI `GitView`:
  - header (branch / upstream / ahead-behind);
  - grouped Changes list with checkboxes and the diff pane (extract `FileDiffView` from
    `ReviewFileDetailControl` if needed);
  - branch suggestion strip, message editor with a 72-character hint, Commit;
  - page registration, nav item, **Go to Git** / **Git: Commit** palette entries.
  _2026-12-08: Built in both front ends; the shared `FileDiffView` wasn't extracted._

  _(R6, NFR-4)_

## Phase F: Push, PR, finishing, persistence

- [x] T25 Push: `GitService.PushAsync` (upstream detection, `-u`), confirm dialog, auth-error
  hint with **Open Terminal**. Integration test against a local bare remote. _(R6.7)_
  _2026-12-08: Built._
- [x] T26 PR *(can be cut, open question 1)*: `GhCli` (availability, `pr create` with a body
  file, URL parse), visibility rules, drafted title/body, confirm. Tests with a fake CLI. _(R6.8)_
  _2026-12-08: Not built: cut (open question 1)._
- [x] T27 `SpecFlowSessionStore`: snapshot DTO (v1), per-directory key, debounced save and save
  on shutdown, load on folder change, drop when the spec is missing (Home notice), archive of 20.
  Wire up the Home Resume card (T7). Tests. _(R7, R3.2)_
  _2026-12-08: Not built. Superseded by reopening the saved project at startup (Epic 36 T24)._
- [x] T28 Completion view on the Git page: summary from the timeline, Next spec / Remove from
  working list / Back to Home, `FinishSession()` → archive, all steps ✓ on the rail. Replaces
  Epic 34's ToDo completion banner. Both front ends. Tests. _(R6.9)_
  _2026-12-08: Built (`FlowCoordinator.FinishFlow`)._

## Phase G: Verification and docs

- [ ] T29 WinUI UI tests:
  - nav groups in both modes;
  - AC-2 with `FakeLlmRunner` and fake check commands;
  - Git page on a temp repo (AC-5, AC-7);
  - Resume (AC-6).
  _2026-12-08: Open. See Epic 36 W4._

  _(AC-8, AC-9)_
- [ ] T30 Manual, Avalonia with the real CLI: AC-1 to AC-7 on a throwaway repo with a local bare
  remote; one push / PR pass against a real GitHub remote.
  _2026-12-08: Open. Done together with Epic 36 T33._
- [x] T31 README (the flow, Test and Git pages, Settings ▸ Flow), `ROADMAP.md` Epic 35 status, and
  confirm Epic 34's "Amended by Epic 35" notes match what was built.
  _2026-12-08: README and ROADMAP Epic 35 status updated._
- [ ] T32 Verify on Windows: `Paarde.Windows.slnx` builds, T29 passes, transitions and nav groups
  look right in light / dark / high contrast.
  _2026-12-08: Open. See Epic 36 W1–W4._
