# Tasks — Usability improvement

## Tasks

### Foundations

- [ ] T1 Add `FlowNames` (one name per step and flow action) and make `FlowCoordinator.DisplayName`, the rail, headers, buttons and palette entries read from it, so `Folder`, `Implement` and `Git` never reach the UI _(R6.1, R6.2)_
  - [x] T1.1 Add `FlowNamingTests` next to `StaleWordingTests`. Both shells' XAML and the Presentation string sources use only `FlowNames` step names, and there are no exception type names or dotted identifiers outside Details. Switch string-matching tests to automation ids where needed _(R6.1, R6.2, R6.3)_
- [ ] T2 Add `FlowErrorMessage` (WhatWentWrong, WhatToDoNext, optional `FlowFix`, Details) and the `FlowFix` record. Route the `SpecDraftRunner`, Build, Test and Save error sites through it, and add a collapsed Details expander in Avalonia then WinUI _(R2.4, R6.3, R7.1)_
  - [ ] T2.1 Unit tests: raw text, exception types and paths appear only in Details, and every flow error has a what-next line _(R2.4, R6.3)_

### Where am I, what next

- [ ] T3 Add `FlowGuidance.Purpose(FlowStep)` and `IFlowStepPage.FlowNextAction` (defaulting to `FlowPrimaryLabel`), plus `PurposeText` and `NextText` on `FlowGuideViewModel`. Override `FlowNextAction` on pages where the next action isn't the primary button (for example Spec while a draft runs). Render both lines in the page header in Avalonia and WinUI _(R1.1, R1.2, R1.3, R7.1, R7.2)_
  - [ ] T3.1 `FlowGuidanceTests`: every step has a one-sentence purpose, every covered page state has non-empty purpose and Next: text, and Next: changes after approve or apply _(R1.1, R1.2, R1.3)_
- [ ] T4 Add `StateLabel` and `ShapeKind` to `FlowRailStepViewModel` (check, filled ring, hollow number, lock, clock), and make its tooltip show the title, the purpose and any blocked or waiting reason. Show the same tooltip on keyboard focus in both front ends _(R1.4, R1.5, R7.1)_
  - [ ] T4.1 `FlowRailViewModelTests`: each state has a distinct label and shape, and the tooltip includes the purpose and the blocked reason _(R1.4, R1.5)_
- [ ] T5 Add `SpecWorkspaceViewModel.PhaseSummary` (for example "Design is open · 1 of 3 phases approved"), built from the same data as `SpecRailText`, and show it above the phase tabs in both front ends _(R1.6, R7.1)_

### Explain every unavailable control

- [ ] T6 Add a `ReasonHost` wrapper per front end that carries the tooltip and focus on disabled controls (Avalonia first, then WinUI) _(R2.1, R7.1)_
- [ ] T7 Give every flow command `XCommand` a paired `XDisabledReason` and, where the user can fix the blocker, an `XFix`, computed next to `CanExecute` from the existing reason sources. Bind them through `ReasonHost` and show the primary button's fix as a link under the footer _(R2.1, R2.2)_
  - [ ] T7.1 `DisabledReasonConventionTests`: use reflection to check each command has a reason, the reason is non-empty whenever `CanExecute` is false, and a XAML scan finds every command-bound Button or MenuItem with a disabled tooltip _(R2.1, R2.2)_
- [ ] T8 Add `EmptyStateViewModel` and `IFlowStepPage.EmptyState`, plus a shared `EmptyStateView` per front end, for no project, no spec, no changes, no test commands and no commits _(R2.3, R7.1)_
  - [ ] T8.1 `EmptyStateTests`: each of the five empty states has text and a runnable action _(R2.3)_
- [ ] T9 Give every interactive control in the flow a tooltip that says what it does, with the text kept in Presentation _(R3.1, R7.2)_

### Hints and glossary

- [ ] T10 Add `FlowHint`, `FlowHints.All`, `IHintService` / `HintService` (at most one hint per step, dismissals stored in `Hints.Dismissed`, the master switch in `Hints.Enabled`, on when unset, turning hints on clears dismissals) _(R3.2, R3.3, R3.4, R3.5, R7.3)_
  - [ ] T10.1 `HintServiceTests`: one hint per step, a dismissal survives a new service instance, turning hints on restores dismissed hints, and hints are on by default _(R3.2, R3.3, R3.4, R3.5)_
- [ ] T11 Show the current hint (text, dismiss, glossary link) under the Next: line through `FlowGuideViewModel.Hint` in both front ends, and add Settings ▸ Basic ▸ Show hints _(R3.2, R3.3, R3.4, R7.1, R7.2)_
- [ ] T12 Add `FlowGlossary` (spec, phase, requirement, task, apply, review, run configuration, Headroom, token optimization) and a `GlossaryViewModel` with `Show(term)`, rendered as a Glossary section on Tools ▸ Help in both front ends _(R3.6, R7.1, R7.2)_
- [ ] T13 Add term links ("What's a phase?") beside headings and hints that carry a `GlossaryTerm`, opening Help at that entry _(R3.7)_
  - [ ] T13.1 `FlowGlossaryTests`: every R3.6 term has an entry, and every hint and page `GlossaryTerm` resolves _(R3.6, R3.7)_

### Optimize token usage

- [ ] T14 Move the Headroom setup operations out of `HeadroomSetupViewModel` into a shared `HeadroomSetupActions`, and keep the Settings panel's behaviour unchanged _(R5.5)_
- [ ] T15 Add `TokenOptimizationBundle` (`Headroom.RouteAllPrompts`, `Headroom.IntegrationEnabled`) and `ITokenOptimizationService` / `TokenOptimizationService` with the Off / Checking / SetupNeeded / On states, `MissingSteps`, the enable sequence, owned-key disable, `TokenOptimization.Intent` / `OwnedKeys` persistence and a startup `RefreshAsync` _(R5.3, R5.4, R5.5, R5.6, R5.8, R5.9, R7.3)_
  - [ ] T15.1 `TokenOptimizationServiceTests`: setup missing gives SetupNeeded with no keys written, finished setup gives On with keys written, unticking restores only owned keys, and intent survives a restart _(R5.3, R5.4, R5.5, R5.6, R5.8)_
- [ ] T16 Make the Settings Headroom toggles write through `TokenOptimizationService`, so a Settings change updates the checkbox and the checkbox updates Settings. Add a test that only the service and `HeadroomSetupActions` write bundle keys _(R5.7)_
- [ ] T17 Add `TokenOptimizationViewModel` and the Project step block (checkbox, Recommended badge with a one-line explanation while off, status text, inline missing-setup steps, and a tooltip listing the bundle), shown whenever a project is open, in Avalonia then WinUI _(R5.1, R5.2, R5.5, R5.6, R5.9, R7.1)_
- [ ] T18 Add `RoutedThroughHeadroom`, `TokensSaved` and `FailureKind` to `LlmRunResult`. Set them in `HeadroomRoutingRunner` (with an optional `ITokenSavingsSource`), keep them through `CostRecordingRunner` / `AgentCostLedger`, and make `UsageFormatter` show Optimized / Not optimized and a savings figure only when one is known _(R5.10, R5.11)_
  - [ ] T18.1 `UsageFormatterTests` and `HeadroomRoutingRunnerTests` for the optimized label and the savings figure _(R5.10, R5.11)_
- [ ] T19 Add a read-only status bar indicator (Token optimization: on / off / setup needed) that opens the Project step, in both front ends _(R5.10, R7.1)_
- [ ] T20 When Headroom fails while optimization is on, return `HeadroomUnavailable` without calling the inner runner. Map it in `FlowErrorMessage` to "Headroom isn't working, so nothing was sent" with the Fix Headroom setup and Turn optimization off actions _(R5.6, R5.12)_
  - [ ] T20.1 `HeadroomRoutingRunnerTests`: a proxy failure never calls the inner runner and offers both fixes _(R5.12)_

### Guided tour

- [ ] T21 Add `IFlowCoordinator.PreviewStep`, which shows a step read-only without changing `ActiveStep`, gates or undo, with coordinator tests _(R4.4)_
- [ ] T22 Add `TourStop`, `FlowTour.Stops` (seven stops covering the five steps in order) and `TourViewModel` (Next / Back / Leave, `StartAsync`, `OfferOnStartupAsync` using `Tour.Offered` / `Tour.Seen`) _(R4.1, R4.2, R4.3, R4.4, R4.6, R7.3)_
  - [ ] T22.1 `TourViewModelTests`: eight stops or fewer, the five steps in order, every stop has an anchor, leaving writes only the tour flags, and the offer happens once across two starts _(R4.2, R4.3, R4.4, R4.6)_
- [ ] T23 Add the `TourAnchor.Id` attached property and a `TourOverlay` TeachingTip (centred when an anchor is missing) in Avalonia then WinUI, and offer the tour on first start _(R4.1, R4.2, R7.1, R7.2)_
- [ ] T24 Add the restart entry points: Tools ▸ Help ▸ Take the tour, and command palette entries for Start guided tour, Open glossary, Turn hints on/off and Optimize token usage _(R4.5, R3.4, R3.6, R5.1)_

### Verification

- [ ] T25 Avalonia render tests: headless renders of every flow page with purpose, Next: and hint lines, the token block in each state and a tour stop, plus a visual-tree check that every disabled control has a tooltip _(R1.1, R1.2, R2.1, R5.1, R7.1)_
- [ ] T26 WinUI FlaUI smoke tests (run only when asked): ticking the checkbox updates Settings, and the tour can be started from Help and left _(R5.7, R4.5, R7.1)_
- [ ] T27 Manual first-time walkthrough on a fresh profile (AC-1). Confirm both solutions build with 0 warnings and that test pass counts don't drop against the baseline _(R7.1, R7.2, R7.3)_
