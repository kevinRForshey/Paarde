# Design — Spec-driven flow

Companion to `requirements.md` in this directory. Implements R1–R7.

## Summary

| Layer | New / changed pieces |
| --- | --- |
| `Paarde.Core` | `ImplementationRequest` / `ImplementationItem` models; `ImplementationPromptBuilder`; prompt `PresetImplementSpecItemsV1.txt`; `ClaudeJsonResponse.CompletedItems` / `ItemNotes`; `SpecItemIdAssigner`; `SpecEditor.AddNote`. |
| `Paarde.Presentation` | `ISpecFlowCoordinator` / `SpecFlowCoordinator` (singleton, owns `SpecFlowSession`s), `FlowBarViewModel`, `ImplementViewModel` (page host), changes to `SpecTodoViewModel` (implement buttons, verify mode, This run filter, Needs More Work), `PromptViewModel` (accepts a request, shows the items chip), `TutorialViewModel` (reports apply results), `HistorySessionRow` (spec + run). |
| Front ends | `ImplementView` (Flow/Wizard), Editor-mode nav redirect, `FlowBar` control, ToDo verify banner / badges / note editor, nav changes. |

## Flow coordinator

```csharp
public interface ISpecFlowCoordinator
{
    SpecFlowSession? Current { get; }                 // for ISpecWorkingSet.Active
    event EventHandler? Changed;

    ImplementationRequest BuildRequest(IEnumerable<SpecItem> items);   // R3.2
    void StartImplementation(ImplementationRequest request);           // → Implement / Compose (R3.3)
    void OnRunCompleted(RunResult result, ClaudeJsonResponse? response);
    void OnApplied(ApplyResult result, BuildTestResult? buildTest);    // → can Verify (R4.6)
    void GoToVerify();                                                 // → ToDo verify mode (R5.1)
    void AcceptVerification();                                         // R5.4
    void DiscardClaims();
}

public sealed class SpecFlowSession
{
    public string SpecPath { get; }
    public int RunNumber { get; }
    public FlowStep Step { get; }                     // Folder, Spec, ToDo, Implement, Verify, Done
    public ImplementationRequest? Request { get; }
    public IReadOnlyList<string> ClaimedIds { get; }
    public IReadOnlyDictionary<string, string> AgentNotes { get; }
    public RunSummary? LastRun { get; }               // files applied, build/test result
    public DateTimeOffset StartedAt { get; }
}
```

- Kept in memory and keyed by spec path (R7.1, R7.2). Listens to `ISpecWorkingSet.ActiveChanged`
  and `IWorkingDirectoryContext.Changed`.
- `PromptViewModel` and `TutorialViewModel` don't know the coordinator exists. They raise
  existing or new events (`RunCompleted`, `Applied`), and the coordinator subscribes. This keeps
  Compose / Review usable outside the flow.

## Item IDs (R3.2, NFR-2)

`SpecItemIdAssigner.Assign(SpecDocument)`:

- An item whose title starts with a task ID matching `^[A-Z]{1,3}\d+(\.\d+)*\b` (`T7`, `F2.1`)
  uses that ID.
- Every other item gets `i<n>`, numbered in document order. Generated IDs, and a map from ID to
  `SpecItem.Key` plus title, are stored in the request so the claims map back after edits. Lookup
  is by `Key` first, then by an exact title match under the same ancestor path. Anything that
  can't be found is reported as "item no longer in spec".

## Prompt (R3.3, R4.1, R7.4)

`ImplementationPromptBuilder.Build(request, previousRun?)` fills in
`PresetImplementSpecItemsV1.txt`:

```
You are implementing part of the spec at {{SpecPath}}.

Spec context:
{{ContextFiles}}               (requirements.md / design.md, each fenced, truncated per limit)

Implement ONLY these items:
{{Items}}                      ("- [T7] Epic ▸ Feature ▸ title" + "  Note: …" lines)

{{PreviousRun}}                (run ≥ 2: "In run N you claimed X; the user found these not done: …")

In addition to the usual fields, include:
  "completedItems": ["<id>", ...]    ids you fully implemented
  "itemNotes": { "<id>": "<what remains>" }   for anything partly done
```

Compose's normal pipeline is unchanged: instruction template, depth and attached context files
are still added, and the user's text is this filled-in preset. It arrives the way History's
Re-run / Fork does, through a `PromptLaunchRequest` extended with an optional
`ImplementationRequest` and `AutoRun = false`. The Compose chip (R3.3) binds to
`PromptViewModel.ActiveImplementationRequest`. Removing an item there rebuilds the prompt text if
the user hasn't edited it yet; if they have, it asks first.

## Response parsing (R4.1, R4.2, NFR-3)

- `ClaudeJsonResponse` gains `List<string>? CompletedItems` and
  `Dictionary<string,string>? ItemNotes`.
- `ClaudeJsonResponseParser` validation stays the same when there's no request. With a request,
  IDs that weren't in it are dropped and logged, never treated as validation errors, so the
  retry loop doesn't fire.

## ToDo changes

- **Buttons:** `ImplementSelectedCommand` and `ImplementRemainingCommand`, both through
  `ISpecFlowCoordinator.BuildRequest` + `StartImplementation`.
- **Verify mode:** `SpecTodoViewModel.EnterVerify(session)` applies `SetChecked(true)` for each
  claimed item, as pending edits (the existing pending / Save model). It sets
  `SpecTodoItemViewModel.RunBadge` (`Claimed` / `NotDone` / none) and switches the filter to
  `SpecTodoFilter.ThisRun` (a new enum value, not saved). The banner binds to
  `VerifyBanner` (text, build/test result, Accept / Discard Claims).
- **Accept** = `SaveAsync` followed by `coordinator.AcceptVerification()`. **Discard Claims** =
  undo only the run's pending checks. Track them as a set of keys and uncheck them. If there are
  no other pending edits, use Revert instead.
- **Needs More Work:** `SpecEditor.AddNote(item, text)` (Core). It adds a child task-list line
  `Note: <text>` (checkbox style matching the item's children, or `- [ ]` under a heading),
  unchecks the item, and records the note in the session. Notes are ordinary items, so they
  round-trip and show in the checklist.
- **Completion (R6):** watch `Done == Total` after a save, then show the banner. **Next Spec**
  calls `ISpecWorkingSet.SetActiveAsync` on the first later entry with open items, wrapping around
  to the start of the list.

## Implement page / nav

- `ImplementViewModel` (singleton, both modes) wraps `AssistantPanelViewModel`. That class stays,
  because it already composes Compose and Review and tracks the selected sub-tab.
  `ImplementViewModel` adds the flow bar, the **Build & test after apply** toggle, and the
  **Auto-send follow-up runs** toggle. `ImplementView` hosts the existing `ComposePanelControl` and
  `ReviewPanelControl` in a `TabView` (wide window: Compose and Review side by side, as an option
  for later).
- `AssistantPanelViewModel`'s "run finished" handler always calls `ShowReview()` and navigates
  to Implement. The `InterfaceMode` branch goes away (R1.3).
- **Removing the dock (R1.3):**
  - Delete the Assistant column, splitter and toggle button from `ExplorerView` in both front
    ends, and the `ExplorerAssistantPanelWidth` setting key. Leave the old value in user settings;
    it's harmless.
  - Remove `ExplorerViewModel.AssistantPanel`.
  - Keep `AssistantPanel.Review.AttachExplorer(this)`. Review still uses Explorer's open tabs to
    open proposed files with inline diffs, so it is wired up in the `ExplorerViewModel`
    constructor, or by DI if Explorer no longer holds the panel.
  - Check and update `specs/unified-workbench` and `specs/editor-focus-layout` tests that assume
    the dock: zen mode no longer hides the Assistant panel, and the WinUI Explorer page checks
    change.
- **WinUI memory:** `ReviewFileDetailControl` already has its own diff view. Removing the dock
  takes away an editor host rather than adding one.
- **Auto-send (R3.3a, R3.3b):** `PromptLaunchRequest.AutoRun` is set by the coordinator as
  `session.RunNumber >= 1 && settings.AutoSendFollowUps`, where `RunNumber` counts completed runs.
  The first run is therefore never auto-sent, whatever the toggle says. The toggle is saved under
  `SpecFlowSettingsKeys.AutoSendFollowUps`, per working directory.
- Removed palette commands, shortcuts and settings for the dock are listed in T10 so none are
  left behind.
- `NavIcons.Implement = "construction"`. Add the glyph to the Epic 33 subset list.

## Flow bar

`FlowBarViewModel` is computed from `ISpecFlowCoordinator.Current`, the working directory and
`ISpecWorkingSet.Active`. It provides the steps (state Done / Current / Upcoming / Disabled), the
progress text and the run number. It's a shared control in each front end, placed at the top of
`SpecsView`, `SpecTodoView` and `ImplementView`. Clicking a step navigates through `INavigationService`.

## Testing

- **Core:** `SpecItemIdAssignerTests` (task IDs, generated IDs, stability after inserts and
  deletes), `ImplementationPromptBuilderTests` (items, notes, context truncation, previous-run
  section), parser tests for the new fields with and without a request, and `SpecEditor.AddNote`
  round-trip tests.
- **Presentation:** `SpecFlowCoordinatorTests` (full loop with fake runner, apply and build/test;
  cancelled run; switching active spec keeps state; Next Spec), `SpecTodoViewModel` verify-mode
  tests (claims are pending, badges, This run filter, Accept saves, Discard Claims undoes only
  claims, Needs More Work), `PromptViewModel` request/chip tests, `FlowBarViewModelTests`.
- **WinUI UI tests:** nav order in both modes; AC-1 with `FakeLlmRunner` returning a canned
  reply with `completedItems`.
- **Manual:** AC-1 to AC-4 against a throwaway folder in Avalonia, with the real CLI.

## Risks

- **Agents over-claim.** This is why claims are only pending changes and need Accept (Goal 3).
- **Prompt size** with large specs: context files are truncated with the existing limit. The
  items list is never truncated, and a warning appears if it's very long.
- **Losing the side-by-side view.** Editor-focused users lose the prompt panel next to the code.
  Review's per-file diff and **Open in Explorer** cover the review side. A split Implement layout
  (Compose beside a file) can follow if it's missed.
- **Removing the dock touches Epic 25 / 28 code and tests.** Do it as its own task (T10) with the
  test updates, before adding the flow UI.
- **Auto-send runs without the user looking.** Only from run 2, only when opted in, and still
  gated by Review / Apply and Verify / Accept.
