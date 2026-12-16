# Implementation tasks — Ease of use: ready, start, recover

Implements `requirements.md` using `design.md` (proposed Epic 39). Each task ends with the
requirements it covers. Each phase leaves both solutions building with 0 warnings and test pass
counts not dropping. Phases A–E are Avalonia. WinUI is the W* follow-ups.

## Phase 0 — Find the friction

- [ ] T0 Run the whole flow with the real `claude` CLI on a small real project (R0.1's script).
      Write `specs/ease-of-use/friction-log.md`. Capture real auth-failure output for T2. Fold new
      findings into `requirements.md` or defer them explicitly. Can be done together with Epic 36
      T33 and Epic 37 T22. _(R0.1–R0.3)_

## Phase A — Cheap and visible: defects, undo, no dead ends

- [x] T1 Fix the Spec step phase control clipping and the picker summary trimming, with a render
      checkpoint at 1000 px. _(R9.1, R9.3)_
      _2026-12-11: Done. Picker column takes the slack (`Auto,*,Auto,Auto`), the phase control sizes to content; closed picker shows the name only, summary in the list and tooltip. Render checkpoint "Spec step, tasks locked at 1000 px" asserts the three tabs aren't clipped._
- [x] T2 Strip the requirement-reference suffix from task row titles. Unit test it on the tasks
      fixture used by the render test. _(R9.2)_
      _2026-12-11: Done. `SpecBuildContext.WithoutReferences`; `SpecChecklistBuilder` uses it when the row has reference chips. `SpecChecklistBuilderTests` on the render fixture; render checkpoint asserts no raw suffix._
- [x] T3 Find why "Approve the tasks ✓" looks enabled on a locked phase and fix it. Add a render
      assertion. _(R9.4)_
      _2026-12-11: Done. Cause: the footer bound a null command with no `IsEnabled`. `FlowFooterViewModel.IsPrimaryEnabled` bound in both shells; a locked phase now offers "Open the <first unapproved phase> →" instead of a dead Approve. Footer unit test plus render assertion._
- [x] T4 Save step: one Initialize action, and the explanation in the page column. _(R9.5)_
      _2026-12-11: Done. In-page button removed (Avalonia and WinUI); footer says "Initialize a git repository"; the explanation is a card in the flow column._
- [x] T5 `FlowUndoService` and `IFlowSpecSource.MarkTasksOpenAsync`, with tests (undo, untick,
      clear after commit, nothing to undo). _(R3.3–R3.5)_
      _2026-12-11: Done. `IFlowUndoService` / `FlowUndoService` (singleton) over `TryUndoLastApply`; `IFlowSpecSource.MarkTasksOpenAsync`, and `QuickSpec.MarkOpen` for a spec that isn't open. Cleared on commit and on project change. `FlowUndoServiceTests` (8)._
- [x] T6 Build step Applied card: **Undo these changes**. Test step ⋯: **Undo the last apply**.
      Hide `ReviewPanelControl`'s undo buttons in the flow. Render checkpoint. _(R3.1, R3.2, R3.6)_
      _2026-12-11: Done. Build Applied card "Undo these changes" (back to Ready with the same task, result in the help line); Test step Other options "Undo the last apply" (back to Build); `ReviewPanelControl.ShowUndoButtons="False"` on the Build step. Covered by `BuildStepViewModelTests.UndoAfterApply_…`; no render checkpoint, since reaching Applied headless needs a real apply with modal dialogs._
- [x] T7 Quick run records each task's batch in `FlowUndoService`. _(R3.1, R3.4)_
      _2026-12-11: Done. Each task's apply (and the fix) is recorded with its tick; the commit clears it. Two `QuickRunViewModelTests`._
- [x] T8 `StepState.Waiting`, `SpecBuildGate.BlockingPhase`, rail marker and tooltip, with tests.
      _(R4.1, R4.4)_
      _2026-12-11: Done. `StepState.Waiting` from `IFlowCoordinator.SetBuildWaitingReason`, set by the Spec and Build steps through `FlowGuidance.BuildWaitingReason` (names the real blocker: the gate's own reason says "design" even when the requirements block). Rail: muted step, ◷ marker, "Build: approve the requirements first" tooltip, still clickable. `GateResult.BlockingPhase`. Tests in `FlowCoordinatorTests`, `SpecGateTests`, `SpecStepViewModelTests`._
- [x] T9 Blocked Build primary: **Open the <phase> →** through `ISpecStepNavigator.ShowPhase`, and
      **Choose or start a spec →** with no spec. Render checkpoint. _(R4.2, R4.3)_
      _2026-12-11: Done. `ISpecStepNavigator` / `SpecStepNavigator` is a go-between (Spec already depends on Build); the Spec step selects the phase after the refresh that navigating starts (`SpecStepViewModel.Navigation.cs`, split out for the 800-line limit). Blocked Build: "Open the <phase> →" with the same reason as the rail; no spec: "Choose or start a spec →" until a request is typed. Unit tests plus the Build step render checkpoint._

## Phase B — Ready check

- [x] T10 Core: `IReadinessProbe`, `AgentProbe`, `GitProbe`, `ChecksProbe`, with fake-process
      tests and the 5 s timeout. _(R1.1, R1.3, NFR-3)_
      _2026-12-11: Done. `Paarde.Core/Readiness`: probes take a `ReadinessContext` filled by Presentation from settings (not design §1's signature), so Core doesn't know Presentation's setting keys. `AgentProbe` runs `claude --version` (or checks the stored API key); `GitProbe` runs `git rev-parse`; `ChecksProbe` reads configured or detected commands. `ReadinessProbeTests` with a fake process runner, including a hanging one._
- [x] T11 `SignedInProbe`. Settle the open question in design §1 (a token-free status command).
      Add `RunFailureClassifier` with cases from T0's captured output. _(R1.1, R1.5)_
      _2026-12-11: Done. Settled: `claude auth status` (CLI 2.1.332) prints JSON with `loggedIn` and no token. The email it also prints is never shown. Fallbacks when it's missing: `ANTHROPIC_API_KEY`, then the credentials file, then ⚠ "can't tell yet". Login command on the card: `claude auth login`. `RunFailureClassifier` phrases come from the CLI's known messages; re-check against T0's captured output._
- [x] T12 `ReadinessViewModel`, `IAgentGate`, re-run triggers. Gate the draft, build and quick-run
      commands with the reason. _(R1.3, R1.4, R1.6)_
      _2026-12-11: Done. `ReadinessViewModel` (singleton, also `IAgentGate`): probes in parallel under one 5 s limit (a timeout is ⚠ "Didn't answer in 5 s"); re-runs on project change, on showing the Project step (covers Settings, which has no change event) and on Check again. Gate blocks only on Agent ✕; Spec drafting, Build Run agent and quick run turn off with "Fix the agent setup on the Project step." `ReadinessViewModelTests` plus a gate test per step._
- [x] T13 Row actions: install link, choose executable, copy login command, initialize git, set
      commands inline. _(R1.2)_
      _2026-12-11: Done. Agent: Choose executable… (saved to the CLI path setting, then re-checked) and How to install; API key missing: Open Settings. Signed in: Copy login command. git ⚠: Initialize a repository. Checks: Set commands inline (prefilled from detection). Clipboard and browser are view code in `MainView.axaml.cs`._
- [x] T14 Ready card on the Project step, collapsed when all is well. Render checkpoints: all ✓, and
      Agent ✕. _(R1.1, R1.6, NFR-2)_
      _2026-12-11: Done. Card under the open project on `MainView`; one line "Ready to go ✓" with Details when all is well (git ⚠ still counts). Render checkpoints "Project step, ready to go" and "Project step, agent missing" use stub probes swapped onto the card, so they don't depend on this machine. Screenshots stay out of docs (they show the project path)._
- [x] T15 Auth failure after a run: message, link to the Project step, Signed in row ✕.
      _(R1.5)_
      _2026-12-11: Done. `PromptViewModel` classifies a failed run: the status gets "Sign-in problem — see the Project step.", `IsSignInProblem` is set and the Ready card's Signed in row goes ✕ until Check again (which also clears the flag). Build step: "Fix sign-in on the Project step →". Tests in `BuildStepViewModelTests` and `ReadinessViewModelTests`._

## Phase C — One way to start

- [x] T16 `PlanningLevel`, `PlanningSuggester` (pure, tested), last pick per project, footer
      primary switching on the choice. _(R2.2, R2.3)_
      _2026-12-11: Done. `ViewModels/Planning`: `PlanningSuggester` (≤ 25 words with a fix/rename/typo/bump/"update the"/"change the … text" verb → Just do it when available; ≤ 60 → Task list; else Full spec) and `PlanningOptionViewModel`. `SpecStepViewModel.Planning.cs` (partial, for the 800-line limit): suggestion debounced 300 ms; a pick in the card sticks for that form; the last pick is saved per folder in `FlowSettingsKeys.LastPlanningByFolder` (a dictionary like `LastSpecByFolder`, not design §2's hashed key) and used only while the description is empty, following design §2 rather than R2.3's "last pick wins". Footer: "Draft requirements →" / "Draft tasks →" / "Start quick run →" (hands the description to the quick run and starts it; the quick run card shows progress). `PlanningSuggesterTests`, five `SpecStepViewModelTests`._
- [x] T17 Describe card: three option cards with help lines and Suggested chip. "Write it myself"
      as a link. Remove the separate Quick prompt buttons. Just do it disabled under enforced review
      with the reason. Render checkpoint. _(R2.1, R2.4–R2.6)_
      _2026-12-11: Done. Option cards are buttons (keyboard-reachable, accessible name = label + help), side by side, stacked under 900 px; the disabled Just do it shows the quick run's blocked reason in place of its help (enforced review, no folder, agent gate). "or write the requirements yourself" link; Quick prompt buttons gone from the describe card and the picker row. Render checkpoints "Spec step, planning choice" and "… at 800 px"._

## Phase D — Test setup and agent visibility

- [x] T18 Merge `SuggestedChecks.Detect` into `RunConfigurationDetector.DetectChecks`. Move the
      tests first, then repoint them. _(R5.4)_
      _2026-12-11: Done. `SuggestedChecks` is now a record in `Paarde.Core.Models`; `RunConfigurationDetector.DetectChecks` (static) runs one rule table (.NET, Node, Rust, Go, Python, Maven, Gradle; .NET also finds a `*.csproj` two levels down). The Test step, quick run and Ready check all call it. The detection tests moved from Presentation to `RunConfigurationDetectorChecksTests` in Core (Presentation −10, Core +10)._
- [x] T19 Test step: no run strip without a configuration, unrecognized-project text, **Skip
      checks →**. Render checkpoint. _(R5.1–R5.3)_
      _2026-12-11: Done. `FlowGuideViewModel.ShowRunTools` on the Test step needs `RunPanelViewModel.HasConfigurations`. `TestViewModel.IsUnrecognized` shows the "doesn't recognize this kind of project" text; with both commands empty the primary is "Skip checks →", and "Save checks →" once one is typed. Unit tests in `TestViewModelTests` and `FlowCoordinatorTests`; the "Test step" render checkpoint asserts all three._
- [x] T20 `ToolActivityFormatter`, the new usage format (cost left out when null), and
      `AgentRunStatusControl` on Spec drafting, Build running and quick run, with **Show output**.
      _(R6.1, R6.2, R6.4)_
      _2026-12-11: Done. `ToolActivityDescriber` names edits, writes and commands too. `Helpers/ToolActivityFormatter` (relative path, truncation, "Editing 2 files") feeds `PromptViewModel.LatestActivity`. `Helpers/UsageFormatter`: "$0.04 · 12.3k in / 1.1k out · 38 s", each part only when reported, "<$0.01" under a cent; replaces the `Prompt_UsageSummary` resource. Avalonia `AgentRunStatusControl` (takes the run as `Run`, not DataContext, so its bindings never see the page's view model) on the Spec drafting card, the phase busy card, the quick run card and the Build running card; on Build the output opens by itself once the run ends (No changes). Tests: `ToolActivityFormatterTests`, `UsageFormatterTests`, `ToolActivityDescriberTests`; render checkpoint "Build step, agent running"._
- [x] T21 `AgentCostLedger`. Check every `RunPromptAsync` call site feeds it. Spec and project
      totals in the UI. _(R6.3)_
      _2026-12-11: Done. The grep showed design §6 was wrong: the tutorial, the editor tab and `ReviewQuestionService` call the runner directly. So `CostRecordingRunner` wraps the registered `ILlmRunner` (outermost, around Headroom routing) and records every run; a run counts toward the open spec when it ran in that spec's project. Spec total: a muted line under the Spec picker (not in its row, which T1 sized for 1000 px). Project total: the rail's project-name tooltip (Avalonia and WinUI). `AgentCostLedgerTests`, `FlowCoordinatorTests.Rail_ToolTipAddsTheProjectCost`._

## Phase E — Settings and keyboard

- [x] T22 Settings Basic / Advanced split, with no key changes. `SettingsSearch` (pure, tested)
      and the section filter. Render checkpoint. _(R7.1–R7.4)_
      _2026-12-12: Done. Basic: theme, agent, build/test, code review. Everything else is in an "Advanced" Expander; About stays last. Each section is a `settings-section` StackPanel whose keywords are its `Tag` plus its own labels, watermarks and option text; no binding or settings key changed (82 bindings, was 81 plus the search box). Search auto-expands Advanced while it has a query and restores its state when cleared; "No settings match" when nothing does. `SettingsSearchTests`; render checkpoints "Settings, basic first", "Settings, search", "Settings, search cleared". WinUI in W4._
- [x] T23 `FlowPrimaryIsKeyboardSafe` on every flow page, with a test that Apply, Approve, Commit
      and Push are never safe. _(R8.1)_
      _2026-12-12: Done. Default member `=> FlowPrimaryIsNavigationOnly`, so Project, Save and the spec-editor adapter only allow navigation (Save's commit is never safe; push is never a primary). Spec, Build and Test override it: draft / try again / write from template / quick run, Run agent / Run again, Run checks / Save and run checks are safe. Apply, Approve, Accept, Stop, Mark done and Leave them open are not. Asserted next to the existing label checks in the Spec, Build, Test and Git page tests, plus `FooterKeyboardShortcut_OnlyRunsKeyboardSafePrimaries`._
- [x] T24 Ctrl+Enter, Alt+1…5 and Ctrl+Shift+P on flow pages. Tooltips. List the shortcuts in
      How Paarde works. _(R8.1–R8.4)_
      _2026-12-12: Done. Window KeyBindings in the Avalonia `ShellView`: Ctrl+Enter → `FlowFooter.RunPrimaryFromKeyboardCommand`; Alt+1…5 → each rail step's `GoCommand`, so blocked steps stay blocked. Ctrl+Shift+P was already window-wide. The footer primary's tooltip adds "Ctrl+Enter" when safe (`PrimaryToolTip`), and rail steps show "(Alt+N)" (`ToolTipWithShortcut`; the accessible name is unchanged). `FlowGuidance.Shortcuts` is listed under How Paarde works. WinUI binds the two tooltips; its key bindings are part of W4._

- [x] T24a Hand-editing tasks on the Spec step: Edit on every phase, not blocked by the phase lock;
      "Open in task editor" moves to ⋯. Avalonia and WinUI. Tests. _(R9.6)_
      _2026-12-13: Done. `SpecPhaseViewModel.CanEdit`, `Edit` and `WriteFromTemplate` no longer check
      `IsLocked`. The Tasks card shows the same in-place Markdown editor as the other phases, and the old
      "Edit tasks" button (it went to the ToDo page, whose source view is read-only) is now "Open in task
      editor" under ⋯._
- [x] T24b Requirement coverage on the Tasks card is one quiet line, not a warning banner listing
      every uncovered ID; the IDs are behind "Show the gaps", and a task list with no tasks shows no
      coverage at all. _(R9.7)_
      _2026-12-14: Done. `SpecPhaseViewModel.CoverageText` is "Tasks cover N of M requirements.";
      `CoverageDetails` / `ToggleCoverageDetailsCommand` hold the gaps. The approve-with-gaps dialog
      still lists them (`CoverageSummary`). Avalonia only: WinUI's Tasks card doesn't show coverage._

## Phase F — Verify

- [ ] T25 Repeat T0's run with the same project and script. Compare against the friction log.
      Every logged item is fixed, deferred with a reason, or has a new task. _(R0, Goals 1–5)_
- [ ] T26 Before/after screenshots of each changed page for the PR (`PAARDE_RENDER_SHOTS`).
      _(NFR-2)_

## Follow-up — WinUI (checked on Windows)

- [ ] W1 Ready card on the Project step. _(R1)_
- [ ] W2 Planning choice on the describe card. _(R2)_
- [ ] W3 Undo on Build Applied and Test, and the Waiting rail state with the blocked-Build
      primary. _(R3, R4)_
- [ ] W4 `AgentRunStatusControl`, Settings Basic / Advanced, keyboard bindings. _(R6–R8)_
