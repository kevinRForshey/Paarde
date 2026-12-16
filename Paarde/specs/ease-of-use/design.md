# Design — Ease of use: ready, start, recover

Implements `requirements.md`. Logic goes in `Paarde.Core` / `Paarde.Presentation`. Avalonia views
bind to it. WinUI gets the views as follow-up tasks (W*).

## 1. Ready check (R1)

### Core

```csharp
public enum ReadinessState { Checking, Ok, Warning, Failed }

public sealed record ReadinessResult(ReadinessState State, string Status, string? Detail = null);

public interface IReadinessProbe            // one per row
{
    ReadinessCheckKind Kind { get; }        // Agent, SignedIn, Git, Checks
    Task<ReadinessResult> CheckAsync(string projectFolder, CancellationToken ct);
}
```

Probes:

- `AgentProbe`:
  - Claude CLI: `ExecutablePathResolver.ExistsOnPath`, then `<exe> --version` through
    `ProcessCommandRunner` with a 5 s timeout. Status is "Claude Code 2.x found".
  - Anthropic API: a key is present in `SecureStorageService`. No network call (NFR-3).
- `SignedInProbe` (Claude CLI only). This is best-effort, because the CLI has no documented
  token-free status call we rely on:
  - `ANTHROPIC_API_KEY` set in the environment Paarde passes to the CLI: **Ok**, "Using an API key".
  - Otherwise, a credentials file the CLI writes (`~/.claude/.credentials.json`) exists: **Ok**,
    "Signed in".
  - Otherwise: **Warning**, "Paarde can't tell yet. If the first run fails, sign in with
    `claude` then `/login`."
  - **Failed** after a run's error is classified as auth (R1.5, below), until Check again.
  - *Open question, settle in T1:* if the installed CLI has a status command that spends no
    tokens (e.g. `claude auth status`), use it first. Probe for it once, by its exit code.
- `GitProbe`: `git --version`, then `git rev-parse --is-inside-work-tree`.
  - Not on PATH: **Failed**.
  - Not a repository: **Warning**, with the Initialize action.
- `ChecksProbe`:
  - `BuildTestSettingsKeys` set: **Ok**.
  - Otherwise, the shared detector (§5) has a suggestion: **Ok**, "Will use `dotnet build` ·
    `dotnet test` (detected)".
  - Otherwise: **Warning**.

`RunFailureClassifier.IsAuthFailure(LlmRunResult)` in Core matches the CLI's auth errors
(`"Invalid API key"`, `"/login"`, `"authentication"`, exit text and stream `result` subtype). It's
a pure function, with cases taken from real CLI output captured during R0.

### Presentation

- `ReadinessViewModel` (singleton): `Rows` (`ReadinessRowViewModel`: Kind, State, Status,
  ActionLabel, ActionCommand), `CheckAgainCommand`, `IsAllGood`, `IsExpanded`, `AgentBlocked`.
- Re-runs on `IFlowCoordinator.WorkingDirectoryPath` change and on Settings saves of
  runner/executable/checks keys. Probes run with `Task.WhenAll` under a 5 s linked token. A timeout
  is **Warning**, "Didn't answer in 5 s".
- `IAgentGate { bool IsBlocked; string? Reason; }`, implemented by `ReadinessViewModel` (R1.4).
  These consume it:
  - `SpecStepViewModel.CanDraft`, `CanDraftRequirements`
  - `BuildStepViewModel` run command
  - `QuickRunViewModel` Start

  Each adds `|| gate.IsBlocked` to its CanExecute and surfaces `gate.Reason` where it already
  shows a disabled reason.
- R1.5: `PromptViewModel`, after a failed run, calls `RunFailureClassifier`. On auth, it sets
  `readiness.MarkSignedInFailed()` and appends "Sign-in problem — see the Project step." to the
  failure text, with a `GoTo(FlowStep.Folder)` link.

### View

A `card` at the top of `MainView` (the Project step), shown when a project is open. The rows use the
same ✓/⚠/✕ glyph template as the Test step's check rows (`CheckRowViewModel` styling). When
`IsAllGood` is true it collapses to one line (R1.6).

## 2. One way to start (R2)

- `PlanningLevel { FullSpec, TaskList, JustDoIt }` in Presentation.
- `SpecStepViewModel`:
  - `SelectedPlanning` and `SuggestedPlanning`.
  - `PlanningOptions`: label, one-line help, `IsSuggested`, `IsEnabled`, `DisabledReason`.
  - `FlowPrimaryLabel` / `FlowPrimaryCommand` switch on `SelectedPlanning` to the existing
    `DraftRequirementsCommand`, `DraftSpecCommand` (quick spec) and `QuickRun.StartCommand`. Just
    do it hands the description to `QuickRunViewModel.Prompt` and starts the run without showing
    the separate Quick prompt card. The card stays the run's progress view.
- `PlanningSuggester.Suggest(string description, bool reviewEnforced)` is a pure function in
  Presentation:
  - **Just do it** when the description is ≤ 25 words and starts with or contains a fix/rename verb
    ("fix", "rename", "typo", "bump", "update the …", "change the … text"), and review isn't
    enforced.
  - **Task list** when it's ≤ 60 words.
  - **Full spec** otherwise.

  Tests cover each rule and the enforced override. The suggestion recomputes on description
  changes, debounced 300 ms. It never overrides an explicit pick made in this card.
- The last explicit pick is saved per project folder (`FlowSettingsKeys.LastPlanning:<hash of
  folder>`). It's used when the description is empty and ignored once the suggester has text to go
  on. Rationale: someone who always uses Task list shouldn't fight the default. Someone typing a
  big feature should still see Full spec suggested.
- View: three radio-style option cards in one row (stacked under 900 px). The "Suggested" chip uses
  the existing `chip` class. The "or write the requirements yourself" link binds
  `WriteSpecMyselfCommand`. The Quick prompt buttons at `SpecStepView.axaml` lines ~111 and ~263
  are removed (R2.5).

## 3. Undo in the flow (R3)

The undo machinery exists and stays: `IApplyOrchestrationService.TryUndoLastApply`,
`RevertAllApplied` and the backup store. What's new is ownership by the flow:

- `FlowUndoService` (Presentation, singleton) tracks the **last applied, uncommitted batch** for
  the flow:
  - file paths;
  - the task IDs that apply ticked (from `BuildStepViewModel.TaskDoneText`'s source, the IDs
    passed to `IFlowSpecSource.MarkTasksDoneAsync`);
  - the spec path.

  It's set by `BuildStepViewModel` after a successful apply and by `QuickRunAgent` per task.
  `GitViewModel` clears it after a successful commit (R3.5).
- `FlowUndoService.UndoAsync()`:
  1. Confirms through `IDialogService` with the file list.
  2. Calls `TryUndoLastApply`.
  3. Unticks the recorded task IDs through a new `IFlowSpecSource.MarkTasksOpenAsync(ids)`, the
     mirror of `MarkTasksDoneAsync`, built on the same SpecTodo lossless editor.
  4. Returns a `RevertResult` summary.
- `BuildStepViewModel`: `UndoCommand` is shown in `IsApplied`. After undo it returns to `Ready` for
  the same `_currentTask` (R3.3).
- `TestViewModel`: `UndoLastApplyCommand` is in the outcome card's ⋯ menu, and is visible while
  `FlowUndoService.HasBatch`. After undo: `GoTo(FlowStep.Implement)`.
- The existing Undo/Revert buttons on `ReviewPanelControl` are hidden in the flow
  (`ShowUndoButtons="False"` from `BuildStepView`), because before Apply there's nothing new to
  undo. Tools ▸ History keeps Revert all (R3.6).

## 4. No dead-end steps (R4)

- `StepState.Waiting` is added. `FlowCoordinator.GetStepState` returns it for `Implement` when
  `IFlowSpecSource.GetBuildContext()` says `CanBuild == false`. The reason comes from
  `Gate.BuildBlockedReason`, or "choose or start a spec" when none is open. `GetBlockedReason` is
  unchanged: Waiting is clickable and Blocked isn't. The rail marker is muted with a small clock
  glyph, and the tooltip comes from the existing `ToolTip` switch.
- `SpecBuildGate` gains `BlockingPhase` (`SpecPhase?`): the first phase that isn't approved.
- `BuildStepViewModel` blocked state:
  - `FlowPrimaryLabel` is `Open the {phase} →`.
  - `FlowPrimaryCommand` calls `IFlowCoordinator.GoTo(FlowStep.Spec)`, then
    `ISpecStepNavigator.ShowPhase(phase)`. That's a small new interface implemented by
    `SpecStepViewModel`, which selects the phase tab.
  - With no spec: **Choose or start a spec →** (R4.3).
- Test and Save: no change (R4.4).

## 5. Test step setup (R5)

- One detector: `RunConfigurationDetector` already scans language roots. It gains
  `DetectChecks(folder) : IReadOnlyList<SuggestedChecks>`, with the rules moved from
  `SuggestedChecks.Detect` into the same data-driven table. `SuggestedChecks` stays as the record
  type, and `SuggestedChecks.Detect` is deleted. Tests are moved over unchanged first, then pointed
  at the detector, so coverage proves R5.4.
- `TestViewModel`:
  - `IsUnrecognized` (no suggestions, no saved commands) drives R5.3's text.
  - Primary label: **Skip checks →** when both fields are empty, else **Save and run checks**.
    Skip continues to the outcome with "Nothing was tested" (same as quick-run R4.1's no-checks
    path).
- `FlowGuideViewModel.ShowRunTools` also requires `RunPanelViewModel.HasConfigurations` on flow
  pages (R5.2).

## 6. See the agent work (R6)

- `AgentRunStatusViewModel`, a small view model built on `PromptViewModel`'s existing streams:
  - `LatestActivity`: last entry of `ToolActivityLog`, shortened by
    `ToolActivityFormatter.Short(...)`, for example "Reading src/Todo.cs" or "Editing 2 files".
  - `ElapsedTimeDisplay` and `StreamProgressDisplay` (existing).
  - `UsageSummary` (existing): its format becomes "$0.04 · 12.3k in / 1.1k out · 38 s". Tokens are
    shown compact, and the cost is left out when null (R6.4).
- The same small `AgentRunStatusControl` replaces the ad-hoc status text in three places:
  - SpecStepView's drafting card
  - BuildStepView's running card
  - QuickRun's card

  The raw output box goes behind **Show output** (an expander-less toggle, R6.1).
- `AgentCostLedger` (singleton, in memory): `Add(projectFolder, specPath?, LlmRunResult)` is
  called from `PromptViewModel` after every run. It exposes `ForSpec(path)` and
  `ForProject(folder)`. Spec drafting, revision, review-question generation and quick runs all go
  through `PromptViewModel` or `SpecDraftRunner`, so one call site covers them. Check this in T17
  by grepping `RunPromptAsync` call sites.

## 7. Settings (R7)

- `SettingsView.axaml` sections move: **Basic** first, then an **Advanced** `Expander`.
- `SettingsViewModel.SearchText`: each section's `Border` gets `Tag` = its search keywords
  (header + labels, collected once at load from its TextBlocks). A `SettingsSectionFilter` behaviour
  hides non-matching sections and auto-expands Advanced while a search is active. The filter logic
  is a pure function in Presentation (`SettingsSearch.Matches(keywords, query)`) with tests. Only
  the walking of the visual tree is in the view.
- No setting keys change (R7.4).

## 8. Keyboard (R8)

- `IFlowStepPage.FlowPrimaryIsKeyboardSafe` (default interface member: `=>
  FlowPrimaryIsNavigationOnly`). Pages set it true for draft, run-agent, run-checks and skip
  primaries. Apply, Approve, Commit and Push leave it false.
- `FlowFooterViewModel.RunPrimaryFromKeyboardCommand`: executes only when safe and enabled.
- `ShellView.axaml.cs` adds the window `KeyBinding`s:
  - Ctrl+Enter → `RunPrimaryFromKeyboardCommand`
  - Alt+1…5 → `FlowRail.Steps[i].GoCommand`
  - Ctrl+Shift+P → command palette, which is already registered. Check in T25 that it isn't shadowed
    on flow pages.

  TextBoxes with `AcceptsReturn` that bind Ctrl+Enter themselves handle it first, so routing gives
  them priority.
- Tooltips: the footer's primary shows "Ctrl+Enter" when safe. Rail steps show "Alt+N".

## 9. Defects (R9)

| Defect | Likely cause / fix | Where |
|---|---|---|
| R9.1 Tasks tab clipped | Segmented control has a fixed width in the picker row's `Auto` column, so the third button is cut off. Size to content, and let the picker column take the slack (`*` with `MinWidth`). | `SpecStepView.axaml` picker row |
| R9.2 `_(R1.1)_` in task rows | The row title is the raw Markdown line. Strip the trailing requirement-reference suffix with the same regex that extracts the refs. | the tasks phase checklist builder (`SpecChecklistBuilder` / `SpecPhaseViewModel`) |
| R9.3 Picker summary cut | `TextTrimming=CharacterEllipsis` on a fixed width. Use `WordEllipsis` and a `ToolTip` with the full summary. | `SpecStepView.axaml` |
| R9.4 Approve looks enabled on a locked phase | Check first: `CanApprove` already excludes `IsLocked`, so either the footer's primary isn't bound to it, or the accent style hides the disabled state. Fix whichever it is, and add a render assertion that the footer button `IsEnabled == false` there. | `FlowFooterViewModel`, `Flow.axaml` |
| R9.5 Two git buttons | Drop the in-page button. Left-align the explanation in the `flow-page` column. | `GitView.axaml` |

## 10. Testing

- Unit tests:
  - every probe, with fake process runners and a temp HOME;
  - `RunFailureClassifier`;
  - `PlanningSuggester`;
  - `FlowUndoService`, including untick and clear-on-commit;
  - `GetStepState` returning Waiting;
  - the blocked Build primary;
  - the detector's merged rules;
  - `ToolActivityFormatter`, `AgentCostLedger` and `SettingsSearch`;
  - the keyboard-safe gating.
- Render checkpoints as listed in NFR-2, added to the existing flow render test.
- R0's friction log is the manual test. Phase F repeats it and compares.
