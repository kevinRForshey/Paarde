# Design — Code mode

Implements `requirements.md` (proposed Epic 42).

## 1. Overview

One shell, two arrangements of it. A new `WorkMode` (Spec | Code) is owned by `IWorkModeService`
in `Paarde.Presentation`. A few shell-level view models react to it: toolbar, layout, documents,
Flow tree, shortcuts, command palette, and the Agent panel's session. Pages never branch on it
(NFR-3). The one structural change is a second **agent session**, so Code-mode runs can't leak into
the spec pipeline (R5.8–R5.10).

```
                        IWorkModeService  (Current, ModeChanged, per-folder memory)
                               │
   ┌──────────────┬────────────┼──────────────┬───────────────┬──────────────────┐
   ▼              ▼            ▼              ▼               ▼                  ▼
 MainToolbar   Workbench    Workbench      FlowTree /      ShellShortcuts /   AgentSessions
 (switch,      Layout       Documents      ToolWindow      CommandPalette     (Spec | Code)
  stepper ↔    (profile     (step tab      Catalog         (Ctrl+Shift+M,       │
  breadcrumb)   per mode)    hidden,        (Flow hidden)   Alt+1–5 → Spec)     ▼
                             start page)                                      AssistantPanel
                                                                              shows Active
```

## 2. Core

- `Paarde.Core.Models.WorkMode { Spec = 0, Code = 1 }`. In Core because `RunSession` records it.
- `RunSession` gains `WorkMode Mode` (default `Spec`, so existing history files read unchanged).
  History shows a "Code" chip on Code-mode sessions (R5.7).
- `IPromptResultStore` / `PromptResultStore` stay as they are. Code mode gets a **second instance**
  (§4), not a new contract.

## 3. Presentation — the mode

```csharp
public interface IWorkModeService : INotifyPropertyChanged
{
    WorkMode Current { get; }
    bool IsCode { get; }                     // binding convenience
    event EventHandler<WorkModeChangedEventArgs>? ModeChanged;   // (Old, New)
    void Set(WorkMode mode);                 // no-op when equal (R1.3); saves (R2.1)
    void Toggle();
    Task LoadForFolderAsync(string? folder); // R2.2; called when the project changes
    bool HasSeenCodeIntro { get; }           // R7.2
    Task DismissCodeIntroAsync();
}
```

- `WorkModeService` is a singleton registered in `AddPaardePresentation()`.
- Settings: `WorkModeSettingsKeys.ModeByFolder` = `"WorkModeByFolder"`
  (`Dictionary<string,string>` keyed by the normalized folder path, like `LastSpecByFolder`), and
  `WorkModeSettingsKeys.CodeIntroDismissed` (`bool?`). It never touches `Interface.Mode` (R2.4).
- Saving goes through `ILocalSettingsService` with fire-and-forget logging, like `LastSpecByFolder`.
  A failed save is logged, and the switch still happens.
- `FlowCoordinator` calls `LoadForFolderAsync` when the working directory changes, so `Current` is
  correct before the first shell layout pass.
- `ModeChanged` fires synchronously on the UI thread. Subscribers only flip observable properties,
  so NFR-2's 100 ms budget is easy to meet, and a test asserts no subscriber awaits.

## 4. Presentation — two agent sessions (R5.8–R5.10)

**Today:** `PromptViewModel`, `TutorialViewModel`, `CodeReviewViewModel` and `IPromptResultStore`
are singletons, shared by the Build step, the Test step, the spec trace, `OpenFilesViewModel`'s
diff gutters, the Explorer tree's change badges and the Agent panel.

**Change:** an `AgentSession` record groups one of each, and `AgentSessions` holds two.

```csharp
public sealed record AgentSession(WorkMode Mode, PromptViewModel Prompt, TutorialViewModel Review,
                                  CodeReviewViewModel CodeReview, IPromptResultStore Results);

public sealed partial class AgentSessions : ObservableObject   // singleton
{
    public AgentSession Spec { get; }   // = the existing singletons (unchanged consumers)
    public AgentSession Code { get; }   // built by AgentSessionFactory with a new PromptResultStore
    public AgentSession Active { get; } // follows IWorkModeService
}
```

- **The Spec session is the existing singletons.** The Build step, Test step, Spec step
  (`SpecDraftRunner`), Quick run (`PromptQuickRunAgent`), the Save step's commit trailer
  (`GitViewModel` → `CodeReviewViewModel`), `IPromptLauncher`, the trace and Verify keep their
  constructor dependencies, so they can't see Code-mode results (R5.9). This is the main reason for
  the design: the spec pipeline isn't touched. The full list is in tasks.md T1.
- **The Code session** is built by `AgentSessionFactory` with a fresh `PromptResultStore`. Three
  shared services are bound to the Spec store (T1), so it also gets its own version of each:
  - A `RunSessionStore` over the Code store, writing to the same Sessions folder. The shared one reads
    the Spec store when it saves, so a Code run would be recorded with the Spec result.
    `RestoreLastSession` (start-up) skips `Mode == Code` sessions. Otherwise a restart would put a
    Code run into the Build review (AC-8).
  - An `ApplyOrchestrationService` whose applies push an *untraced* entry (spec folder null) onto the
    shared `TraceStore`. That store reads `TargetSpecFolder` / `TargetTasks` from the Spec store, so a
    Code apply after a traced Build run would otherwise be written into that task's `trace.json`.
    Pushing an untraced entry, instead of skipping `RecordApply`, keeps the stacks aligned: Undo is
    one stack for the whole app (backups and `IApplyHistoryStore` are shared), and
    `RemoveLastApply` must pop the Code apply, not the Spec apply before it.
  - A `PromptViewModel` with its own settings keys for the saved prompt text and attached paths
    (`Code.` prefix; timeout, preset and depth stay shared). It follows
    `IWorkingDirectoryContext.Changed` and never calls `SetCurrent`, so only the flow sets the
    project.
  It has no `IPromptLauncher` registration, so the flow can't prefill it.
- **Consumers that follow the active mode** depend on `IActivePromptResults` instead of
  `IPromptResultStore`. It forwards `Tutorial`, `Files` (with its `CollectionChanged`) and
  `PropertyChanged` from `AgentSessions.Active.Results`, and raises a reset on `ModeChanged`.
  - `OpenFilesViewModel` opens a run's files from `Files.CollectionChanged`, and a tab's gutter is
    its own `PendingChange`, set once. On a switch it re-points each open tab's `PendingChange` at
    the active session's proposal for that path, or null (R5.10). It listens to both sessions'
    `TutorialViewModel` link and focus events, and both call `AttachOpenFiles`.
  - `ExplorerTreeViewModel` reads `Files` only when the tree is rebuilt. It recomputes the touched
    set on the forwarded change. `FileTreeNodeViewModel` has no dependency (it is given the set).
  - `ExplorerViewModel` only passes the store to its test-only fallbacks. It takes
    `IActivePromptResults` for them and drops its unused field.
- `AssistantPanelViewModel` gets `Session => sessions.Active` and binds `Compose`/`Review` through
  it. Its tab flip on a finished run listens to both stores, but only flips for the active one.
  `HistoryViewModel`'s Fork/Rerun goes through it, so it lands in the active session. T15 decides
  whether a Code-mode session forks into Code.
- `ReadinessViewModel` clears `IsSignInProblem` on both sessions' prompts, not only the Spec one.
- The "Prompt" and "Review" tool-page tabs (`PageService`, `WorkbenchDocumentsViewModel`) resolve
  the DI singletons, so they always show the Spec session. In Code mode, the Agent panel is where the
  session is shown.
- **Code-mode prompt.** `CodePromptBuilder` (pure, tested) adds the active file path and the
  selection (from `IActiveEditorContext`, extended with `Selection`) as context chips
  (`PromptContextChip`, removable) to the Code session's `PromptViewModel` (R5.1, R5.2). No spec
  text is added.
- **History:** a run records `RunSession.Mode` from the session that started it.
- **Enforced review (R5.6):** the Code session's `CodeReviewViewModel` reads the same
  `IReviewPolicyProvider`, so the policy is identical. It takes the Code session's store and
  `RunSessionStore`, so `AttachReview` lands on the Code run. Apply goes through the Code session's
  `ApplyOrchestrationService` (above). Backups and apply history are shared, so **Undo last apply**
  undoes the newest apply from either mode, as an editor's undo would.
- **Post-apply checks and commits:** only `FlowPageAdapterFactory` sets
  `DeferPostApplyChecksToFlow`, on the Spec session's review. So the Settings build/test checks run
  after a Code-mode apply, as they did before the flow. `GitViewModel` reads only the Spec session's
  `CodeReviewViewModel`, so Code-mode reviews add no commit trailer.

T1 (done 2026-12-19) listed every `IPromptResultStore` / `PromptViewModel` / `TutorialViewModel` /
`CodeReviewViewModel` consumer. The classification is in tasks.md T1's Done note, and this section
reflects it.

## 5. Presentation — shell view models

| View model | Change |
|---|---|
| `MainToolbarViewModel` | `WorkMode Mode`, `IsSpecMode`, `IsCodeMode`, `SetModeCommand(WorkMode)`, `ModeSwitchTooltip`. `ShowStepper => IsSpecMode`. `ShowFileBreadcrumb => IsCodeMode` (uses `StatusBarViewModel`'s breadcrumb segments). `SpecBusy` (R6.2) is true while the Spec session's prompt `IsRunning` and the mode is Code. |
| `WorkbenchLayoutViewModel` | A layout **profile** per mode. The Spec profile keeps the existing `Layout.Shell.*` keys, so nobody's layout resets. The Code profile uses `Layout.Shell.Code.*`. On `ModeChanged`, save the outgoing profile and apply the incoming one. A missing Code profile seeds Left = Project, Right = Agent, Bottom = Terminal (R4.4). `IsAvailable(id)` hides `flow` in Code mode (R4.3), and the strips filter on it. |
| `WorkbenchDocumentsViewModel` | `IsStepVisible => mode is Spec`. In Code mode, `Step` stays in `Documents` but is filtered from the visible tab strip (`VisibleDocuments`), so flow state and its view survive (R3.2, R6.1). If `Step` was selected, select the most recent other document, else the start page. A new `CodeStartDocument` (not closable) shows when no other document is open in Code mode (R4.5). |
| `CodeStartViewModel` | Recent files (from `OpenFilesViewModel` history), recent projects (`MainToolbarViewModel.RecentProjects`), `GoToFileCommand`, `AskAgentCommand` (opens Agent, raises `FocusPromptRequested`), `OpenFolderCommand`, intro info bar bound to `HasSeenCodeIntro` (R7.2). |
| `FlowTreeViewModel` | No change. Hidden via the layout. |
| `FlowFooterViewModel` (Back/Next bar) | Hidden in Code mode through `StepDocumentView`, which is itself hidden. No code change expected. |
| `ShellShortcuts` | New `ToggleWorkMode` = `Ctrl+Shift+M`. A `ShellShortcutRouter` (or the existing dispatch in `ShellViewModel`) maps `step.N` and `toolWindow.flow` to "set Spec, then do it" when in Code (R4.6). |
| `CommandPaletteViewModel` | One entry whose title flips: "Switch to Code mode" / "Switch to Spec mode" (R1.4). |
| `FlowGuideViewModel` ("How Paarde works") | One new line plus a "Try Code mode" link that calls `Set(Code)` (R7.1). |
| Focus (R6.4) | `IWorkModeService.ModeChanged` → `WorkbenchDocumentsViewModel` raises `FocusRequested(document)`. The view moves focus. |

## 6. Avalonia

- **`Views/Workbench/WorkModeSwitch`**: a two-button segmented control (two `ToggleButton`s in a
  `Border.segmented`, radio behaviour) in `MainToolbar` before the stepper. `AutomationProperties.Name`
  is "Work mode", and each button sets `AutomationProperties.ItemStatus`/`IsChecked` (R1.6). At
  Minimal density it shows icons (`NavIcons.Specs`, new `NavIcons.Code`) with the labels as tooltips.
  A busy dot sits on the Spec segment (R6.2). Styles go in `Styles/WorkbenchShell.axaml` and use the
  existing accent tokens (one theme, dark and light).
- **`MainToolbar`**: the stepper's `IsVisible` binds to `ShowStepper`, and a `BreadcrumbBar` bound to
  `ShowFileBreadcrumb` takes the same slot.
- **`ToolStrip`**: binds to the filtered collections from the layout (no view logic).
- **`DocumentHost`**: binds its tab strip to `VisibleDocuments`. The Step document's view stays in
  the host's cache, so returning to Spec mode is instant (NFR-2).
- **`Views/Workbench/CodeStartView`**: the start page. Its `DataTemplate` is added in `ShellView`.
- **`ShellView.axaml.cs`**: adds the `Ctrl+Shift+M` window `KeyBinding` through the existing
  `ShellShortcuts.All` loop. No special case.
- **`Views/Workbench/ManualTaskBar`**: a slim accent-edged bar above `DocumentHost`, visible in Code
  mode while a task is active. The **Turn into a spec** button sits in the Agent panel's header, and
  the **Edit code by hand** buttons go on the task rows of `SpecStepView`, `FlowToolWindow` and
  `BuildStepView` (a pencil icon with the label as its tooltip).
- **Agent panel**: `AssistantPanelControl` binds to `Session.Prompt` / `Session.Review`. The context
  chips are an `ItemsControl` above the prompt box in `ComposePanelControl`.

## 7. Bridges between the modes (R8, R9)

### Turn chat into a spec (R8)

- `ChatSpecSeed` (pure, in Presentation): `Build(IReadOnlyList<string> prompts,
  IReadOnlyList<string> changedFiles) → (string Name, string Description)`. The description is
  Markdown: a "What was asked" bulleted list and a "Files involved" list. The name is the first prompt
  run through the existing spec-name slugging (`NewSpecNameSource`). Tested.
- The Code session keeps `IReadOnlyList<string> Prompts` (each sent prompt) and `ChangedFiles` (from
  its applies, minus undone ones) on `AgentSession`, kept up to date by `PromptViewModel` and the
  apply pipeline.
- `ISpecStepNavigator` (exists) gains `StartNewSpec(string name, string description)`.
  `SpecStepViewModel` implements it by running `NewSpec`, then setting `SpecName` and
  `FeatureDescription`. It returns false when `IsDrafting` is true or the describe card already has
  text, so the caller can confirm through `IDialogService` first (R8.5).
- `TurnIntoSpecCommand` lives on `AssistantPanelViewModel` and only shows in Code mode. It calls
  `IWorkModeService.Set(Spec)`, then `FlowCoordinator.GoTo(Spec)` and `StartNewSpec`. It never starts
  `SpecDraftRunner` (R8.3).

### Edit a task's code by hand (R9)

```
 Spec step / Flow tree / Build ──"Edit code by hand"──► ManualTaskService.StartAsync(spec, T6)
        ▲                                                  │ snapshot, persist, Set(Code),
        │                                                  │ open files
        └── Mark done: review? → tick → trace → Set(Spec) ◄┘ task bar in Code mode
```

- **`ManualTaskService`** (singleton, Presentation), with `Active` being
  `ManualTask(SpecFolder, TaskId, TaskText, RequirementIds, StartedAt, SnapshotRef)?` or null.
  - `StartAsync` asks first if another task is active and has changes (R9.4). It snapshots, saves
    `Active` under `WorkModeSettingsKeys.ManualTaskByFolder` (R9.8), switches to Code mode and opens
    files from `TaskFileResolver`.
  - `GetChangedFilesAsync` returns `TracedFile`s with added and removed counts.
  - `MarkDoneAsync`, `StopAsync` and `BackToSpec`.
  - On start-up it reloads `Active` for the folder through `LoadForFolderAsync` (shared with the work
    mode).
- **`TaskFileResolver`** (pure, Core, tested): uses the trace entries for the task first. Otherwise it
  takes backticked paths in the task text that exist under the project folder (R9.2).
- **Snapshot (Core, `IWorkingTreeSnapshot`).** In a git repo, `git stash create` records the working
  tree as a commit object without touching the index, the stash list or the files. An empty result
  (a clean tree) means `HEAD`. At Mark done, `git diff --numstat <ref>` gives changed tracked files
  with counts, and `git status --porcelain` gives new untracked files, which count as all lines
  added. Outside git, the fallback records a content hash of every file saved through
  `OpenFilesViewModel` or applied by the Code session while the task is active, with counts from
  `DiffBuilder` against the backup or first-seen content. The snapshot ref is a string, so it
  persists across restarts (R9.8). A ref that is gone (gc) falls back to "files saved since start".
- **Trace (R9.6.3).** `ITraceStore.RecordManual(string specFolder, string taskId,
  IReadOnlyList<TracedFile> files)` writes `TraceEntry`s with `ApplyId = "manual-<12 hex>"`. It
  doesn't push onto the apply-undo stack, because Undo is for agent applies.
  `RecordApply`'s use of the Spec session's `TargetSpecFolder` is unchanged.
- **Code-session applies during a task (R9.9)** are counted by the snapshot diff in a git repo,
  and by the save/apply hook otherwise. Their trace entries are written once, at Mark done, not at
  apply time, so an abandoned (Stop) hand edit leaves no trace.
- **Review (R9.6.1).** When `IReviewPolicyProvider` says Required or Super strict, Mark done builds
  a read-only `TutorialViewModel` from the changed files (before = snapshot content, after = disk)
  and opens the Code session's `CodeReviewViewModel` over it. It only proceeds once every file is
  ticked and any questions are answered. When review is Off, Mark done goes straight on.
- **Tick (R9.6.2).** `IFlowSpecSource.MarkTasksDoneAsync([taskId])`, the Test step's path, so
  `tasks.md` stays lossless and `spec.json` hashes behave the same. A result of 0 ticked means
  missing or already ticked, and gives the R9.7 message.
- **Task chip (R9.5).** `CodePromptBuilder` adds a `PromptContextChip.Task` while
  `ManualTaskService.Active` is set.
- **UI hooks.** `EditByHandCommand(taskId)` goes on `SpecTodoChecklistViewModel` rows,
  `FlowTreeNode` task rows (`FlowTreeNodeKind.Task`) and the Build step's task list. It's enabled for
  open tasks of an approved task list when no agent run for that task is in progress.
  `ManualTaskBarViewModel` (task text, Mark done / Back to spec / Stop, a changed-file count that
  refreshes on save) shows above the editor in Code mode. `MainToolbarViewModel.HasManualTask` drives
  the badge on the Spec segment (R9.3).

## 8. Wording (NFR-5)

`Resources.cs` gets: `WorkModeSpec` "Spec", `WorkModeCode` "Code", the two R1.5 tooltip sentences,
the palette titles, the R7.2 intro text ("Code mode: edit files directly and ask the agent for
changes. There are no specs or approval steps here, and the agent's changes are still shown for
review before they're applied."), and the start-page labels. `StaleWordingTests` gains
`Editor-focused`, `Wizard mode` and `Vibe` to its banned list.

## 9. Tests

- `WorkModeServiceTests`: default Spec (R2.2), per-folder round trip (AC-4), equal-set no-op, the
  legacy key is never read (R2.4), save failure logged and switch still applied.
- `AgentSessionsTests`: Active follows mode. A result in Code's store doesn't change Spec's store
  and the other way round (AC-8, R5.9).
- `IActivePromptResultsTests`: forwards and re-raises on switch.
- `CodePromptBuilderTests`: file and selection chips, removal, no spec text.
- `MainToolbarViewModelTests`, `WorkbenchLayoutViewModelTests` (profiles, the Code seed, Spec keys
  unchanged), `WorkbenchDocumentsViewModelTests` (step hidden not removed, start page, selection
  fallback), `ShellShortcutsTests` (Ctrl+Shift+M unique, Alt+N switches to Spec).
- `ChatSpecSeedTests`, `TaskFileResolverTests`, `WorkingTreeSnapshotTests` (temporary git repo:
  tracked edit, new file, clean tree, a gc'd ref, non-git fallback), `TraceStoreTests.RecordManual`,
  `ManualTaskServiceTests` (start, persist and reload, one-at-a-time confirm, Mark done with review
  Off and Required, missing or ticked task, Stop leaves no trace).
- `BuildStepViewModelTests` / `TestViewModelTests`: a Code-session result leaves them unchanged.
- Render tests: a `CodeModeWalk` (switch, start page, open file, a fake agent result with a gutter
  and a Review tab, switch back) with no binding errors, a timing assertion for NFR-2, and the two bridges (AC-9, AC-10) against a fake agent. The
  README generator adds `code-mode.png`.

## 10. Docs

- `docs/adr/0009-two-work-modes.md`: amends ADR 5. One shell stays. Code mode is an arrangement
  of it, not a second shell. Pages don't branch on mode. Why a switch is fine now when Epic 26's
  wasn't: one click, no restart, per project, no per-page work.
- `ARCHITECTURE.md` "Runtime shape" gets a Work modes bullet, and the agent-session note goes under
  Composition. README gets a Code mode section and screenshot. `ROADMAP.md` gets Epic 42.

## 11. Decisions and follow-ups

- **Separate sessions instead of tagging results with an origin.** Tagging would make every spec
  consumer filter results, and one missed filter would let a chat tick spec tasks. Separate stores
  make that impossible by construction.
- **Step tab hidden, not closed.** Closing would rebuild the step views and lose transient state
  (R3.2, NFR-2).
- **Spec profile keeps today's keys.** Existing users see no layout change in Spec mode.
- **Chat → spec seeds the describe card and doesn't draft.** The user stays in charge of what the
  spec says. An agent-written summary could come later as a "Summarize" button on the card.
- **Hand edits are traced once, at Mark done**, from a working-tree snapshot, so edits made in the
  terminal or in another editor count too.
- **Follow-ups (not in this epic):** a per-project default mode in `.paarde` project policy, and
  Code-mode inline edit (`Ctrl+K` on a selection).

## 12. Risks

- **Hidden singleton coupling.** Some view model may reach `PromptViewModel` through a service
  locator or event aggregator. T1's spike lists them first, and `AgentSessionsTests` catch leaks.
- **Layout churn.** Swapping profiles while a `GridSplitter` drag is in progress. Profile swaps are
  ignored during a drag (the layout already tracks `DragCompleted`).
- **`git stash create` on large or odd repos** (submodules, LFS). It is read-only, and failure falls
  back to the save-tracking mode with a logged warning. Tests run against a temporary repo.
- **The headless full-shell hang** noted in earlier render-test work. The Code walk reuses the
  existing sweep harness, not a new host.
