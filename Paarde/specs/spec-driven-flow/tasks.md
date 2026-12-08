# Implementation tasks — Spec-driven flow

> **Status (2026-12-08):** most of this epic was reshaped by Epic 35 (`specs/guided-flow/`) and
> Epic 36 (`specs/sdd-workflow/`). Each task below says what was built, what replaced it, or what is still open.

Depends on Epic 33 (`specs/spec-working-set/tasks.md`) being done through T15.

> **Amended by Epic 35 (2026-12-05):** don't build T8's "Build & test after apply" toggle, T9's
> `FlowBarViewModel`, or the verify / completion banners in T7, T11 and T12. Epic 35
> (`specs/guided-flow/`) replaces them with the flow rail and footer, the Test page and the Git
> page's completion view. Build order: `specs/guided-flow/tasks.md`, "Sequencing across Epics
> 33–35".

## Epic: Core

- [x] T1 `ImplementationRequest` / `ImplementationItem`; `SpecItemIdAssigner` with claim lookup
  by key then by ancestor path + title. Tests. _(R3.2, NFR-2)_
  _2026-12-08: Built differently: the request is `SpecBuildContext` / `BuildTask`, with IDs from `TaskIdAssigner` (Epic 36)._
- [x] T2 `PresetImplementSpecItemsV1.txt` and `ImplementationPromptBuilder` (items, notes,
  context files with truncation, previous-run section). Tests. _(R3.2, R4.1, R7.4)_
  _2026-12-08: Built differently: the build prompt comes from `SpecPrompts` and the Build step, not a separate preset._
- [x] T3 `ClaudeJsonResponse.CompletedItems` / `ItemNotes`; parser filtering against a request,
  no validation errors. Tests for both presets. _(R4.1, R4.2, NFR-3)_
  _2026-12-08: Built as `completedTasks` in the agent's reply (Epic 36 T19)._
- [x] T4 `SpecEditor.AddNote` (child task line, unchecks the parent), round-trip tests. _(R5.3)_
  _2026-12-08: Not built. Superseded: the Test step sends failures back to Build instead of per-item notes._

## Epic: Presentation

- [x] T5 `ISpecFlowCoordinator` / `SpecFlowCoordinator` / `SpecFlowSession` (in-memory, per spec,
  follows active spec and working directory). `RunCompleted` / `Applied` events on
  `PromptViewModel` / `TutorialViewModel`. Tests. _(R4, R7)_
  _2026-12-08: Built as `IFlowCoordinator` / `FlowCoordinator` (Epic 35)._
- [x] T6 `PromptLaunchRequest.Implementation`; `PromptViewModel.ActiveImplementationRequest`, the
  items chip and removing an item. Tests. _(R3.3)_
  _2026-12-08: Built as the Build step's request summary (`PromptViewModel.SetRequestSummary`, Epic 35)._
- [x] T7 `SpecTodoViewModel`: Implement Selected / Remaining, verify mode (pending claims, run
  badges, This run filter, banner, Accept / Discard Claims), Needs More Work, completion banner,
  Next Spec. Tests. _(R3.1, R3.4, R5, R6)_
  _2026-12-08: Built differently: Build starts from the open tasks; checking claims moved to the Test step (`CompletionClaimsViewModel`, Epic 36 T21)._
- [x] T8 Build & test after apply toggle and Auto-send follow-up runs toggle (both saved per
  working directory). Build & test is wired to `IBuildTestRunner`, with the result in the session.
  Auto-send sets `AutoRun` only when the run number is 2 or more. Tests, including "run 1 never
  auto-sends". _(R4.4, R3.3a, R3.3b)_
  _2026-12-08: Partly built: build & test became the Test step's checks (Epic 35). Auto-send wasn't built._
- [x] T9 `FlowBarViewModel`; `ImplementViewModel`; `NavIcons.Implement`; palette entries;
  History rows show spec + run. Tests. _(R1.4, R2, R7.3)_
  _2026-12-08: Superseded by the flow rail and the Build step (Epic 35)._

## Epic: Front ends

- [x] T10 Remove the docked Assistant panel, in both front ends:
  - Explorer column, splitter, toggle button and width setting; `ExplorerViewModel.AssistantPanel`.
  - Keep Review's `AttachExplorer` wiring.
  - Remove palette entries and shortcuts that targeted the dock.
  - Update the Epic 25 / 28 tests and WinUI Explorer checks that assume the dock.
  _2026-12-08: Not done by design: Epic 36 keeps the panel on Explorer as the Agent panel (T27)._

  _(R1.3, R1.4)_
- [x] T10a Nav: Implement item after ToDo in both modes (full `ImplementView`), Compose / Review
  nav items removed, "run finished" always goes to Implement ▸ Review. Both front ends.
  _(R1.1, R1.2)_
  _2026-12-08: Superseded: the flow rail plus the Tools menu (Epic 36 T26)._
- [x] T11 Avalonia: `ImplementView`, `FlowBar` control on Specs / ToDo / Implement / Assistant
  panel, ToDo buttons, verify banner, run badges, note editor, completion banner. _(R2–R6, NFR-4)_
  _2026-12-08: Built as the Avalonia `BuildStepView` (Epic 35)._
- [x] T12 WinUI: same as T11. _(R2–R6, NFR-4)_
  _2026-12-08: Built as the WinUI `BuildStepView` (Epic 35)._

## Epic: Verification

- [ ] T13 WinUI UI tests: nav order in both modes; AC-1 with `FakeLlmRunner`. _(AC-5, AC-6)_
  _2026-12-08: Open. `FlowWizardSmokeTests` still assume interface modes; see Epic 36 W4._
- [ ] T14 Manual run of AC-1 to AC-4 in Avalonia with the real CLI against a throwaway folder.
  _2026-12-08: Open. Done together with Epic 36 T33._
- [x] T15 README, `ROADMAP.md` Epic 34 status.
  _2026-12-08: ROADMAP Epic 34 status updated._
