# Implementation tasks — Spec-driven development workflow

Implements `requirements.md` using `design.md` (Epic 36). Each task ends with the requirements it
covers. Each phase leaves the app building, tested and usable, and can ship on its own.

## Phase A — Core spec model

- [x] T1 `Paarde.Core/Specs`: `SpecPhase`, `PhaseStatus`, `SpecKind`, `SpecFolder` (`PathFor`). _(R1.1)_
- [x] T2 `SpecFolderDiscovery.Group` over `SpecFileDiscovery.Discover` output; tests for folders,
      case-insensitive names, `.kiro/specs`, loose files as single documents, ordering. _(R1.1, R1.2, R1.4, NFR-3)_
- [x] T3 `SpecContentHash.Compute` with CRLF / trailing-whitespace normalization; tests. _(R7.2)_
- [x] T4 `SpecStatusFile` read/write (camelCase JSON, atomic write, never throws on read); tests for
      round-trip, missing, empty, corrupt, unknown version. _(R2.2, R7.1, R7.3, R7.4)_
- [x] T5 `SpecGate.Evaluate`: status, locks, needs-review, quick and single-document specs,
      suggested phase, `CanBuild`; table-driven tests over every combination. _(R2.1, R2.3–R2.6, R2.8, R2.9, R3.2)_
- [x] T6 `RequirementIndex.Parse` and `TraceabilityReport.Build`; tests for headings, bold labels,
      parent coverage, unknown refs, `AC-`/`NFR-` excluded from uncovered. _(R5.1, R5.2, R5.4)_
- [x] T7 `TaskIdAssigner` (leading IDs, `#n` fallback, `Find`); tests. _(R6.1)_
- [x] T8 `SpecTemplates.Requirements/Design/Tasks`; tests that the checklist parser ignores the
      guidance comments. _(R9.5)_

## Phase B — Spec step: phases and approval

- [x] T9 `SpecWorkspaceViewModel` (load spec, evaluate gate, Approve / Unapprove / ConvertToFull,
      debounced folder watcher) and `SpecPhaseViewModel` (status text, purpose, view/edit/save);
      tests with temp folders. _(R2.1–R2.9, R3.1–R3.5)_
- [x] T10 `SpecStepViewModel`: picker over grouped specs with a phase summary, uses the workspace,
      and implements the headline/primary table from `design.md`, including `FlowHelp` for disabled
      primaries; remember the last spec per folder (`FlowSettingsKeys.LastSpecByFolder`); tests per
      table row. _(R1.3, R2.4, R3.6, R8.1, R9.3)_
- [x] T11 Approve confirmations: upstream Changed (R2.5) and coverage gaps on Tasks (R5.3), through
      `IDialogService`. _(R2.5, R5.3)_
- [x] T12 Tasks phase: reference chips and coverage summary. _(R3.4, R5.2)_
- [x] T13 Avalonia `SpecStepView` rewrite: picker, phase bar with accessible names, read/edit modes,
      Tasks checklist with chips and coverage InfoBar, status line. _(R3.1–R3.5, NFR-4)_

## Phase C — Agent drafting per phase

- [x] T14 Extract `SpecDraftRunner` from `SpecStepViewModel.DraftSpecAsync` (run, take the first
      `.md` proposal's full content, clear the store and prompt); tests with `FakeLlmRunner`. _(R4.2, R4.4, R4.5)_
- [x] T15 `SpecPrompts.Requirements/Design/Tasks/Revise` with upstream documents (60 KB cap) and the
      template shape; tests for contents and truncation. _(R4.1, R4.3)_
- [x] T16 Draft and Revise commands on `SpecPhaseViewModel`: a new file is written as Draft, while
      an existing file or a revision shows a diff with Accept / Discard. New spec panel: name,
      description, Draft requirements / Write it myself / Quick spec. _(R3.7, R4.2, R4.3, R2.9)_
- [x] T17 `RunSession.Kind` (`Build` | `SpecDraft`, default `Build` on old data); History labels
      draft runs. _(R4.4)_
- [x] T18 Avalonia: drafting overlay (progress, elapsed, characters, Cancel), Revise box, diff
      accept view, New spec panel. _(R3.7, R3.8, R4.3)_

## Phase D — Build reports, Test confirms

- [x] T19 `ClaudeJsonResponse.CompletedTasks` → `ClaudeParsedResponse.CompletedTasks` →
      `IPromptResultStore.CompletedTasks`; prompt template field; parser tests (present, absent,
      wrong type). _(R6.2)_
- [x] T20 `BuildStepViewModel.PrepareFromSpec` uses `TaskIdAssigner`, shows covered requirements,
      refuses without `CanBuild`; `FlowPrompts.Implement` with IDs, requirement/design contents and
      the completion instruction; tests. _(R2.4, R5.5, R6.1)_
- [x] T21 `CompletionClaimsViewModel` (map IDs, confirm list, MarkDone via `SpecEditor.SetChecked` +
      the existing save path, Dismiss, failing-checks warning); `TestViewModel` primary while claims
      are pending; tests. _(R6.3–R6.6)_
- [x] T22 Avalonia: claims card on `TestView`, IDs and chips on `BuildStepView`. _(R6.3, R5.5)_

## Phase E — One shell, flow first

- [x] T23 Remove `InterfaceMode` (enum, settings key use, Settings UI, `ShellView.axaml.cs`
      insertion, mode branches); `ILocalSettingsService.RemoveSettingAsync`; clear the old key on
      startup; update tests. _(R8.2, R8.6)_
- [x] T24 Startup navigation: Spec step when the saved folder exists, otherwise Project. _(R8.1)_
- [x] T25 `FlowGuideViewModel`: Back to <step> on tools pages, `ShowRunTools`; rail Tools flyout,
      project name moved; remove Exit flow; tests. _(R8.2, R8.3, R8.5)_
- [x] T26 Avalonia `ShellView`: Tools flyout, Back-to-flow button, toolbar/output visibility,
      NavigationView items limited to tools. _(R8.2, R8.3, R8.5, NFR-4)_
- [x] T27 Stale-reference sweep: Explorer empty state with **Open a project**, plus every
      user-visible "Prompt page" / "Compose" / "Assistant" string; add a test that greps view and
      string sources for them. _(R8.4, AC-7)_

## Phase F — Guidance

- [x] T28 `FlowGuidance.Why` / `PhasePurpose`; "Why this step?" expander in the step header. _(R9.2, R3.5)_
- [x] T29 How-it-works card on the Project step (`HasCompletedFirstSpec`, `HowItWorksDismissed`,
      Tools ▸ Help brings it back). _(R9.1)_
- [x] T30 Rail sub-text for Spec ("Design · 2/3", "Tasks 3/8"). _(R9.4)_

## Phase G — Verification and docs

- [x] T31 Headless render smoke tests in `Paarde.Avalonia.Tests` (`Avalonia.Headless` + Skia): each
      flow page in its main states renders with no binding errors. _(NFR-1, NFR-4)_
      _Built as `Paarde.Avalonia.RenderTests` (one UI thread per process). It found and fixed two
      transient binding errors (Spec workspace, Build review panel). CI runs it on both jobs._
- [x] T32 Coverage floors still pass (`coverage.runsettings`, 90%). _(NFR-1)_
      _Core 92.5%, Presentation 92.5%._
- [x] T33 Manual: AC-1 with the real CLI on a throwaway folder; AC-2 to AC-6 by hand. _(AC-1–AC-6)_ _2026-12-08: walked through by hand by the maintainer, all six pass._
- [x] T34 Bring `specs/spec-driven-flow/tasks.md` and `specs/guided-flow/tasks.md` checkboxes up to
      date with what's built; check every existing spec still loads. _(R10.1, R10.2)_
      _Every task in both has a dated note; `RepoSpecsLoadTests` loads every `specs/` folder and
      guards the notes._
- [x] T35 README (the SDD workflow up front, spec phases, `spec.json`, Tools menu, removal of
      interface modes) and the `ROADMAP.md` Epic 36 status. _(R9)_
      _README leads with the flow, phases, `spec.json` and Tools menu; ROADMAP has status notes for
      Epics 34–36 and marks Epic 26 (interface modes) superseded._

## Follow-up (Windows; outside this epic's verification)

- [ ] W1 WinUI `SpecStepView` equivalent of T13/T18.
- [ ] W2 WinUI `TestView` / `BuildStepView` equivalents of T22.
- [ ] W3 WinUI shell equivalent of T26 (Tools flyout with Help, toolbar visibility), the "Why this
      step?" expander, the rail sub-text and the How Paarde works card (T28–T30).
- [ ] W4 `Paarde.WinUI.UiTests` updated for the single shell (no mode-specific nav tests).
