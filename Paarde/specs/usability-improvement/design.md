# Design — Usability improvement

## Approach

The flow already has one place that explains itself: `FlowGuidance` (step instructions, Why this step?, How Paarde works) feeds `FlowGuideViewModel` (page header) and `FlowRailViewModel` (step rail). This design extends that seam rather than adding a parallel one. Each new piece is a UI-agnostic service or view model in `Paarde.Presentation`. The Avalonia and WinUI views only bind to it, so wording and behaviour cannot drift between the front ends (R7.1, R7.2), and every new value is stored through `ILocalSettingsService` in the shared settings file (R7.3).

The work falls into five parts:

1. **Self-describing steps** (R1). A purpose sentence and a Next: line come from `FlowGuidance` and `IFlowStepPage`. The rail shows a state marker that doesn't rely on color.
2. **Reasons, empty states and errors** (R2, R6.3). Every flow command gets a matching reason string, and empty states and errors share one small set of view models.
3. **Hints and glossary** (R3). A `HintService` picks at most one hint per step and remembers dismissals. A static `FlowGlossary` backs a Help page and the in-place term links.
4. **Guided tour** (R4). A `TourViewModel` with a fixed list of up to eight stops is drawn as a TeachingTip anchored to named controls.
5. **Optimize token usage** (R5). A `TokenOptimizationService` owns the bundle, the setup state and the sync with Settings. It reuses the existing Headroom pieces (`HeadroomSetupViewModel` logic, `IHeadroomProxyManager`, `HeadroomRoutingRunner`, `HeadroomSettingsKeys.RouteAllPrompts`).

### Decisions on the open questions

- **Q1 (bundle).** The v1 bundle is just **route all prompts through Headroom** (`Headroom.RouteAllPrompts`) plus **Headroom startup check** (`Headroom.IntegrationEnabled`), so the proxy and wiring are checked on launch. The non-goals rule out building new optimizations, and none of the other candidates exist today as a setting. The bundle is a list (`TokenOptimizationBundle.Items`), so an optimization that ships later as its own setting joins by adding one entry and its tooltip line (R5.9).
- **Q2 (default).** Explicit opt-in for everyone. Turning optimization on can start an external process, and `HeadroomSettingsKeys` already sets the rule that this never happens silently. R5.2's Recommended badge carries the nudge instead.
- **Q3 (outside Project).** The checkbox stays on the Project step only. The status bar gets a read-only indicator (Token optimization: on / off / setup needed). Clicking it goes to the Project step, which also covers part of R5.10.
- **Q4 (tour project).** The tour runs against the user's own state and never creates a sample project. Steps the user can't reach yet are shown in a read-only preview (see Tour below).
- **Q5 (label).** The label stays **Optimize token usage**. The explanation line and tooltip name Headroom, and the glossary has a Headroom entry.

## Components and changes

### R1 — Where am I, what next

- **`FlowGuidance.Purpose(FlowStep)`** (new). One sentence per step, for example Spec: Decide what to build and get the plan approved. `DefaultInstruction` and `Why` stay as they are. Purpose is the short line under the step label (R1.1).
- **`IFlowStepPage.FlowNextAction`** (new default member, `string?`). It names the single action that moves the work forward, for example Approve the design or Apply the changes. The default is the page's `FlowPrimaryLabel`, so pages whose big button already is the next action need no change. Pages override it where the next action isn't the primary button (for example Spec while a draft runs: Wait for the draft to finish, or stop it). `FlowGuideViewModel` gains `PurposeText` and `NextText` (Next: …). It already refreshes on every page `PropertyChanged` and coordinator `StateChanged`, so the Next: line follows state changes with no extra wiring (R1.2, R1.3).
- **`FlowRailStepViewModel`** gains `StateLabel` (Done / Current / Not started / Blocked / Waiting) and `ShapeKind`:
  - done: check mark
  - current: filled ring and bold title
  - not started: hollow numbered circle
  - blocked: lock glyph
  - waiting: the existing clock glyph

  Color is never the only signal (R1.4). `ToolTip` becomes Title — purpose, plus the blocked or waiting reason on a second line when there is one. Both front ends already bind it to hover and the accessible name, and keyboard focus shows the same tooltip (R1.5).
- **`SpecWorkspaceViewModel.PhaseSummary`** (new). It reads, for example, Design is open · 1 of 3 phases approved, and is shown above the phase tabs on the Spec page. It is built next to `FlowGuidance.SpecRailText` from the same phase-approval data (R1.6).

### R2 — Explain every unavailable control

- **Reason convention.** Every command a flow view model exposes (`XCommand`) gets a paired `XDisabledReason` (`string?`, null while it can run) and, where the user can fix the blocker, `XFix` (`FlowFix?`). Reasons are computed in the same place as `CanExecute`, so the two can't disagree. Existing reason sources are reused: `SpecGate` reasons, `GetBlockedReason`, `BuildWaitingReason` and readiness rows (R2.1, R2.2).
- **`FlowFix`** record: `Label` plus `ICommand`, for example Open a project → the folder picker, Approve requirements → select that phase, or Add a test command → Settings ▸ Build & test. The view shows it as a link inside the tooltip and, for the page's primary button, as a link under the footer (R2.2).
- **`EmptyStateViewModel`** (`Text`, `ActionLabel`, `ActionCommand`). Used for: no project (Project), no spec (Spec), no changes (Build review), no test commands (Test) and no commits (Save). Each page exposes `EmptyState` (null when it has content). One shared `EmptyStateView` per front end renders it (R2.3).
- **`FlowErrorMessage`** (new helper). It turns an exception or a failed `LlmRunResult` into `WhatWentWrong`, `WhatToDoNext`, an optional `FlowFix` and `Details`. Raw text, exception types and paths go only into `Details`, which the views show in a collapsed Details expander (R2.4, R6.3). Existing flow error sites (`SpecDraftRunner`, Build, Test, Save) route through it.

### R3 — Hints and glossary

- **`FlowHint`** record: `Id`, `Step`, `Text`, `Func<FlowHintContext, bool> AppliesWhen`, optional `GlossaryTerm`. All hints live in one static list, `FlowHints.All`, ordered by priority.
- **`IHintService` / `HintService`** (singleton). `CurrentHint(FlowStep, FlowHintContext)` returns the first hint for the step that applies, isn't dismissed and is allowed while hints are on, or null. That gives at most one hint per step (R3.2). `DismissAsync(id)` adds the id to the persisted dismissed set (R3.3). `SetEnabledAsync(bool)` writes the master switch, and turning it on clears the dismissed set (R3.4). Unset means on (R3.5). A `Changed` event lets `FlowGuideViewModel` re-pick.
- **`FlowGuideViewModel`** gains `Hint` (text, glossary link, dismiss command). The views render it as an InfoBar-style line under the Next: line.
- **Settings ▸ Basic ▸ Show hints** checkbox, bound through `IHintService` (R3.4).
- **`FlowGlossary`** (static). Entries for spec, phase, requirement, task, apply, review, run configuration, Headroom and token optimization, each with one or two plain sentences. **`GlossaryViewModel`** backs a new Glossary section on Tools ▸ Help, next to How Paarde works, and supports `Show(term)` to scroll to one entry (R3.6).
- **Term links** (R3.7). A heading or hint that uses a glossary term carries `GlossaryTerm`, and the view shows a small What's a phase? link beside it that opens the Help page at that entry. Showing the link every time the term appears in a heading or hint is a superset of first time, and simpler and more predictable than tracking first sightings, so the design does that.

### R4 — Guided tour

- **`TourStop`** record: `Id`, `FlowStep?`, `AnchorId`, `Title`, `Body`. **`FlowTour.Stops`** has seven stops:
  1. Welcome (no anchor)
  2. Project, anchored on Open project and the Optimize token usage checkbox
  3. Spec, anchored on the describe box and Draft
  4. Spec approval, anchored on Approve
  5. Build, anchored on the primary button and the review/apply list
  6. Test, anchored on Run checks
  7. Save, anchored on Commit

  That covers all five steps in order (R4.2) and stays within the eight-stop limit (R4.3, which a unit test checks).
- **`TourViewModel`** (singleton): `IsActive`, `CurrentStop`, `Next` / `Back` / `Leave` commands, plus `StartAsync()`. `OfferOnStartupAsync()` checks `Tour.Offered`, shows the offer (Take the tour / Not now) and sets `Tour.Offered` either way, so the automatic offer happens only once (R4.1, R4.6).
- **Preview, not navigation.** The coordinator gets `PreviewStep(FlowStep?)`. While it is set, the shell shows that step's page read-only, with its empty state and disabled primary button showing its reason, without changing `ActiveStep`, gates or undo history. `Leave` or the last stop clears it. Because of this, leaving at any stop changes nothing except `Tour.Seen` (R4.4), and the tour works with no project open.
- **Anchors.** Each front end has an attached property (`TourAnchor.Id`) on the relevant controls, plus a `TourOverlay` that hosts a TeachingTip pointed at the control with the current `AnchorId`. FluentAvalonia and WinUI both have TeachingTip. If an anchor isn't found, the tip is shown centred with no pointer.
- **Restart.** Tools ▸ Help ▸ Take the tour, and a command palette entry Start guided tour (R4.5). The palette also gets Open glossary, Turn hints on/off and Optimize token usage.

### R5 — Optimize token usage

- **`TokenOptimizationBundle`** (static): `Items`, a list of `(SettingKey, Description)`. The descriptions form the checkbox tooltip (R5.9).
- **`ITokenOptimizationService` / `TokenOptimizationService`** (singleton). The single owner of the feature, used by the Project step, Settings, the status bar and the runner path:
  - `State`: `Off`, `Checking`, `SetupNeeded`, `On`.
  - `MissingSteps`: a list of `TokenSetupStep` (`Title`, `ActionLabel`, `ActionCommand`, `IsBusy`, `Error`). The steps, in order: install uv (opens the uv install page only, never installs it; headroom-setup-flow R1.2), install the Headroom CLI, start the proxy, wire this project. The commands reuse the operations behind `HeadroomSetupViewModel` (`CanInstallCli`, `CanStartProxy`, `CanWireProject`). Those operations move into a shared `HeadroomSetupActions` so the Settings panel and the Project step run the same code.
  - `SetEnabledAsync(bool)` and `RefreshAsync(projectPath)`.
  - `event Changed`, raised for any change of intent, bundle settings or setup state.
- **Enable sequence** (R5.3, R5.5, R5.6):
  1. Ticking stores `TokenOptimization.Intent = true`, sets `Checking`, then checks setup.
  2. If anything is missing, the state becomes `SetupNeeded` and the bundle keys are **not** written yet. Runs keep going direct, so no prompt is ever sent through a Headroom that isn't working.
  3. When the last step succeeds (or the check finds nothing missing), the service turns on each bundle key that was off, records it in `TokenOptimization.OwnedKeys` and becomes `On`.
- **Disable** (R5.4): unticking turns off only the keys in `OwnedKeys`, then clears `OwnedKeys` and `Intent`. Keys the user had turned on themselves before ticking stay on.
- **Sync with Settings** (R5.7). The Settings Headroom toggles write through the service instead of straight to `ILocalSettingsService`. The service recomputes the checkbox from the stored keys (On means every bundle key is on) and raises `Changed`, which updates both the Project step and an open Settings page. If the user turns a bundle key off in Settings, that key leaves `OwnedKeys` and the checkbox shows off. `ILocalSettingsService` has no change notification, so this sync only holds because every writer goes through the service. A test enforces that.
- **Persistence** (R5.8). The bundle keys and `Intent` live in the shared settings. On startup the service runs `RefreshAsync` for the last project. If intent is on but setup has gone missing, the state is `SetupNeeded` and the bundle keys stay on, so runs fail loudly (R5.12) rather than silently going direct.
- **`TokenOptimizationViewModel`** (new, owned by the Project step page). It holds the checkbox `IsChecked`, the Recommended badge and its one-sentence explanation while off (R5.2), the Setup needed / On / Off status text, the `MissingSteps` list rendered inline, and the tooltip listing the bundle. It is shown whenever a project is open (R5.1). It's a separate view model so the Project page view model doesn't grow (`ViewModelSizeTests`).
- **Run visibility** (R5.10, R5.11).
  - `LlmRunResult` gains `bool? RoutedThroughHeadroom` and `long? TokensSaved`. `HeadroomRoutingRunner` sets `RoutedThroughHeadroom` on every result it returns.
  - `CostRecordingRunner` / `AgentCostLedger` keep both values, and `UsageFormatter` appends · Optimized or · Not optimized. When `TokensSaved` has a value it also appends · 12.3k tokens saved, and otherwise shows no savings figure.
  - The Project step shows the service state, and the status bar indicator (Q3) shows it on every page.
  - `TokensSaved` is filled only if Headroom reports it. `HeadroomRoutingRunner` may ask the proxy's stats endpoint for a before/after figure through an optional `ITokenSavingsSource`. If that isn't available, the value stays null.
- **Failure** (R5.12). When `EnsureRunningAsync` fails, or a routed run fails with a connection error to the proxy port, `HeadroomRoutingRunner` returns `Success = false` with a new `FailureKind = HeadroomUnavailable` and does not call the inner runner. `FlowErrorMessage` maps that kind to: Headroom isn't working, so nothing was sent. It offers two `FlowFix` actions: Fix Headroom setup (goes to the Project step with the setup list expanded) and Turn optimization off (`SetEnabledAsync(false)`, then lets the user retry).

### R6 — Plain language

- **`FlowNames`** (static) holds the single name of each step (Project, Spec, Build, Test, Save) and each flow action (Draft, Approve, Apply, Run checks, Commit, and so on). `FlowCoordinator.DisplayName`, the rail, headers, buttons, tooltips, palette entries, `FlowHints`, `FlowTour` and `FlowGlossary` all read from it (R6.1).
- Step headings and primary labels are reviewed against R6.2 while adding Purpose and Next. Internal names such as `Folder`, `Implement` and `Git` (the `FlowStep` enum members) never reach the UI.

### Front ends (R7)

Avalonia and WinUI each get the same small set of view pieces: the purpose and Next: lines in the page header, the hint line, the rail markers, `EmptyStateView`, the error Details expander, the token-optimization block on the Project step, the status bar indicator, the Glossary section and `TourOverlay`. Disabled-control tooltips need handling per front end (see Risks). As the epic36 decisions say, Avalonia comes first and WinUI follows in the same task so R7.1 is checked per task.

## Data and interfaces

New settings keys, all in the shared `%AppData%/Paarde/ApplicationData` file (R7.3):

| Key | Type | Default (unset) | Purpose |
|---|---|---|---|
| `Hints.Enabled` | `bool?` | on | R3.4, R3.5 |
| `Hints.Dismissed` | `List<string>` | empty | hint ids, R3.3 |
| `Tour.Offered` | `bool?` | false | automatic offer happened, R4.6 |
| `Tour.Seen` | `bool?` | false | tour opened at least once, R4.4 |
| `TokenOptimization.Intent` | `bool?` | off | the user ticked the checkbox, R5.8 |
| `TokenOptimization.OwnedKeys` | `List<string>` | empty | bundle keys the checkbox turned on, R5.4 |

Existing keys reused: `Headroom.RouteAllPrompts` and `Headroom.IntegrationEnabled` as the bundle, and `FlowHowItWorksDismissed`, which is unchanged and independent of hints.

New or changed interfaces, all in Presentation unless noted:

- `IFlowStepPage`: `string? FlowNextAction => null`, `EmptyStateViewModel? EmptyState => null`, `string? GlossaryTerm => null` (default members, so existing pages compile unchanged).
- `IFlowCoordinator`: `FlowStep? PreviewStep { get; }`, `void PreviewStep(FlowStep?)`.
- `IHintService`: `bool IsEnabled`, `FlowHint? CurrentHint(FlowStep, FlowHintContext)`, `Task DismissAsync(string id)`, `Task SetEnabledAsync(bool)`, `event Action Changed`.
- `ITokenOptimizationService`: as described above.
- `ITokenSavingsSource` (optional): `Task<long?> GetSavedTokensAsync(DateTimeOffset since, CancellationToken)`.
- `Paarde.Core.Models.LlmRunResult`: adds `RoutedThroughHeadroom`, `TokensSaved` and `FailureKind` (an enum: `None`, `HeadroomUnavailable`; open to more later). These are additive init-only properties, so existing runners are unaffected.

All user-visible strings (purpose, hints, tour stops, glossary, status text, error text) live in `FlowGuidance`, `FlowHints`, `FlowTour`, `FlowGlossary` and `FlowNames` in Presentation, never in XAML literals, so both front ends show the same text (R7.2).

## Error handling

- **Setup step fails** (CLI install, proxy start, wiring): the row shows the step's plain-language error and a Try again action, with the raw output under Details. The state stays `SetupNeeded`, and the bundle keys are not written (R5.6).
- **Headroom fails while on**: as described under Failure above. Nothing reaches the inner runner, and the user sees Fix Headroom setup and Turn optimization off (R5.12, AC-6).
- **Settings read/write errors** for hints, tour or optimization are logged and treated as defaults: hints on, tour not offered, optimization off. A broken settings file must never block the flow. A failed write of `Tour.Offered` only means the offer may appear again, which is acceptable.
- **Missing tour anchor**: the tip is shown centred (see Tour). The tour never throws because a control isn't on screen.
- **Unknown hint or glossary id**: a `Hints.Dismissed` id that no longer exists is ignored. A missing glossary term hides the link, and a unit test stops this from shipping.
- **Every flow error message** goes through `FlowErrorMessage`, so the what-happened / what-next form and the Details rule hold everywhere (R2.4, R6.3).

## Testing

Presentation tests (xunit, in `Paarde.Presentation.Tests/Flow` and `Services`):

- `FlowGuidanceTests`: every `FlowStep` has a non-empty single-sentence `Purpose`. For each page view model in each state the existing flow tests already set up, `FlowGuideViewModel` exposes non-empty `PurposeText` and `NextText`, and `NextText` changes after approve or apply (AC-2, R1.3).
- `FlowRailViewModelTests`: every state has a distinct `StateLabel` and `ShapeKind`, and the tooltip contains the purpose and, when blocked, the reason (R1.4, R1.5).
- `DisabledReasonConventionTests`: reflection over the flow view models. Every `XCommand` has an `XDisabledReason`, and in the covered states, whenever `CanExecute` is false the reason is non-empty. A XAML scan of both shells' flow views checks that every command-bound `Button` / `MenuItem` binds a disabled tooltip. Together these are AC-3's automated check, and the `EmptyState` checks below cover the empty-state half.
- `EmptyStateTests`: each of the five empty states has text and a runnable action (R2.3).
- `HintServiceTests`: at most one hint per step, dismissal survives a new service instance over the same fake settings, turning hints on clears dismissals, and hints are on by default (R3.2 to R3.5, AC-7).
- `FlowGlossaryTests`: every R3.6 term has an entry, and every `FlowHint.GlossaryTerm` and page `GlossaryTerm` resolves.
- `TourViewModelTests`: stops number eight or fewer, visit the five steps in order and each name an anchor. Leaving at every stop writes only `Tour.Seen` / `Tour.Offered` (a recording fake settings service checks this) and leaves `ActiveStep` unchanged. The offer happens once across two simulated starts (R4.2 to R4.6, AC-8).
- `TokenOptimizationServiceTests`:
  - ticking with setup missing gives `SetupNeeded` and writes no bundle keys
  - finishing setup gives `On` with the keys written
  - unticking restores only owned keys, and a key that was already on stays on
  - a Settings toggle raises `Changed` and flips the checkbox
  - intent survives a restart

  These cover R5.3 to R5.8 and AC-4, AC-5.
- `HeadroomRoutingRunnerTests`: a proxy failure returns `HeadroomUnavailable` and never calls the inner runner (AC-6), and `RoutedThroughHeadroom` is set on both paths.
- `UsageFormatterTests`: Optimized / Not optimized is always present, and the savings figure appears only when `TokensSaved` has a value (R5.10, R5.11).
- `FlowNamingTests` (alongside `StaleWordingTests`): user text in both shells' XAML and in the Presentation string sources uses only `FlowNames` step names (no Folder, Implement or Git as a step name). Outside Details there are no exception type names (`\w+Exception`) and no dotted code identifiers (R6.1 to R6.3).

Front-end tests:

- `Paarde.Avalonia.RenderTests`: headless renders of each flow page with the purpose, Next: and hint lines, the token block in Off / SetupNeeded / On, and a tour stop. A headless walk over each page's visual tree asserts that every disabled control has a non-empty tooltip, which backs AC-3 on the real views.
- `Paarde.WinUI.UiTests` (FlaUI): a smoke test that ticks the checkbox and sees Settings follow, and one that starts the tour from Help and leaves it. Run only when asked, per CLAUDE.md.
- AC-1 (first-time walkthrough) is a manual check on a fresh profile before the epic closes. AC-9 is the usual bar: both solutions build with 0 warnings and pass counts don't drop against the `Paarde.Core.Tests` baseline.

## Risks

- **Tooltips on disabled controls.** WinUI doesn't show a tooltip on a disabled control, and Avalonia only does with `ToolTip.ShowOnDisabled`. Mitigation: one shared `ReasonHost` wrapper per front end, a Border that carries the tooltip and focus. The headless and XAML checks enforce its use.
- **Settings sync depends on discipline.** `ILocalSettingsService` has no change events, so any code that writes a bundle key directly would break R5.7. Mitigation: a test that only `TokenOptimizationService` and `HeadroomSetupActions` reference the bundle keys for writing. Two running apps (Avalonia and WinUI at once) see each other's change only on the next read, and that is accepted.
- **Ownership edge cases.** If a user ticks the box, then changes a bundle key in Settings, then unticks, `OwnedKeys` must have been updated by the Settings write path. This is covered by the tests above.
- **Savings figure may never appear.** If Headroom doesn't expose per-run savings, R5.11 is met by showing nothing, and the run summary still says Optimized.
- **Hint and tooltip noise.** Adding text to every control can clutter the pages. Mitigation: one hint per step, a short dismissal path, and purpose and Next: limited to one line each. The visual treatment is left to clean-flow-ui / fluent-design-pass.
- **Tour preview mode** touches the coordinator, which every step depends on. Mitigation: preview only changes what the shell displays, never `ActiveStep`, gates or undo, and it has its own coordinator tests.
- **View model size.** `ProjectStep`, `SpecStepViewModel` and `FlowGuideViewModel` are already large, and `ViewModelSizeTests` limits growth. New behaviour goes into new view models (`TokenOptimizationViewModel`, `TourViewModel`, `GlossaryViewModel`, `EmptyStateViewModel`) rather than new members on those classes.
- **Text churn breaks existing tests.** Renaming labels to `FlowNames` may break string-matching tests in both test projects and the FlaUI tests. Those tests should switch to automation ids where they can.
