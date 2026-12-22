# Implementation tasks — Code mode

Implements `requirements.md` using `design.md` (proposed Epic 42). Each task names the requirements it
covers. Each phase leaves the app building (0 warnings), tested and usable. Phase A ships nothing
visible. Phase B makes Code mode reachable, C makes it useful, and D links it to Spec mode.

## Phase A — Foundations

- [x] T1 Spike: list every consumer of `IPromptResultStore`, `PromptViewModel`, `TutorialViewModel`
  and `CodeReviewViewModel`, and classify each one as Spec-only or follows-active. Record the list in
  this task's Done note and amend design §4 if it differs. No code. _(R5.9, R5.10)_
  _Done 2026-12-19._ Searched Presentation, Core and Avalonia (tests left out). Design §4 is amended
  where this differs.
  - **Follows-active (T5, T13):** `AssistantPanelViewModel` (Compose, Review, and the tab flip on the
    store's `Tutorial`). `OpenFilesViewModel` (opens a run's files from the store's
    `Files.CollectionChanged` with a one-time `PendingChange`, and listens to the review's
    `FileLinkRequested` / `FileFocusRequested` / `AttachOpenFiles`). `ExplorerTreeViewModel` (reads
    `Files` for the touched badges, only when the tree is rebuilt). `ExplorerViewModel` (passes the
    store to its test-only fallbacks; the field is otherwise unused). `HistoryViewModel` (Fork/Rerun
    through `AssistantPanel.Compose`). `ReadinessViewModel` (clears `IsSignInProblem` on the Spec
    prompt only; needs both). The Avalonia controls bound to a prompt or review (`AssistantPanelControl`,
    `ComposePanelControl`, `PromptView`, `ReviewView`, `ReviewPanelControl`, `ReviewFileDetailControl`,
    `AgentRunStatusControl`, `PromptMentionInput`) follow whatever DataContext they get.
  - **Spec-only (unchanged):** `BuildStepViewModel` (all four), `TestViewModel` (`CompletedTasks`),
    `SpecStepViewModel` and `SpecDraftRunner`, `PromptQuickRunAgent` / `QuickRunViewModel.Agent`,
    `GitViewModel` (the review's commit trailer and `MarkCommitted`), `FlowPageAdapterFactory`
    (`DeferPostApplyChecksToFlow`), `IPromptLauncher`, `RecentProjectsService` / `MainViewModel` (set
    the prompt's working directory, read its recent folders), `TutorialStepViewModel` (its owning
    review), and the "Prompt" / "Review" tool-page tabs (`PageService`, `WorkbenchDocumentsViewModel`),
    which resolve the DI singletons.
  - **Shared services bound to the Spec store (not in the old §4):** `RunSessionStore` reads the Spec
    store whenever it saves, so a Code run would be recorded with the Spec result, and start-up's
    `RestoreLastSession` would put a Code run into the Build review. `TraceStore.RecordApply` traces
    any apply against the Spec store's `TargetSpecFolder` / `TargetTasks`. Undo is one app-wide stack
    (`ApplyOrchestrationService` backups and history, `TraceStore.RemoveLastApply`). `PromptViewModel`
    saves prompt text, attachments, timeout, preset and depth under fixed keys, and calls
    `IWorkingDirectoryContext.SetCurrent`. `CodeReviewViewModel` takes the store and
    `IRunSessionStore.AttachReview`.
  - **No instance held** (comments or `nameof` only): `FileTreeNodeViewModel`, `CostRecordingRunner`,
    `LlmRunnerSelector`, `IReviewGateSource`, `IWorkingDirectoryContext`, `SettingsViewModel`,
    `TerminalViewModel`, `QuickOpenViewModel`, `HistorySessionRow`, `OpenFileTabViewModel`,
    `PostApplyChecks`, `ApplyBackupStore`, and the Core parsers.
- [x] T2 Core: `WorkMode` enum, and `RunSession.Mode` with default `Spec`. A test that an existing
  history file without the field reads as Spec. _(R5.7)_
- [x] T3 `IWorkModeService` / `WorkModeService` and `WorkModeSettingsKeys`: per-folder memory,
  default Spec, equal-set no-op, the Code intro flag, and `FlowCoordinator` calling
  `LoadForFolderAsync`. `WorkModeServiceTests`. _(R1.1, R1.3, R2.1–R2.4, R7.2)_
  _Done 2026-12-19._ Keys `WorkModeByFolder` (folder → "Spec"/"Code", keyed by
  `WorkModeService.FolderKey`: full path, no trailing separator, case-folded on Windows) and
  `WorkModeCodeIntroDismissed`. A generation counter makes a switch, or a newer folder load, win over
  a load still reading. With no folder the mode is kept and nothing is saved (R2.3). A save re-reads
  the map and writes nothing if the read fails. `FlowCoordinator` takes the service as an optional
  last parameter, so existing tests are unchanged, and start-up awaits the mode load before
  `ResumeAsync` picks the step. The coordinator wiring has no test of its own.
- [x] T4 `AgentSession`, `AgentSessions` and `AgentSessionFactory`. The Spec session wraps the
  existing singletons, and the Code session gets its own `PromptResultStore`. `AgentSessionsTests`
  covers isolation in both directions. _(R5.8, R5.9)_
  _Done 2026-12-19._ `AgentSession` is in `Models`, and `AgentSessions` (with `For(mode)`) and
  `AgentSessionFactory` are singletons in `Services`. The Code session's view models are built with
  `ActivatorUtilities` over its own `PromptResultStore` and a `RunSessionStore` that writes to the
  shared Sessions folder (`ServiceCollectionExtensions.SessionsFolder`). `PromptViewModel` takes an
  optional `PromptSessionOptions`: the Code prompt saves its text and attachments under
  `Code.`-prefixed keys, follows `IWorkingDirectoryContext.Changed` and never calls `SetCurrent`.
  Still to do in later tasks: the untraced `ApplyOrchestrationService` (T14), and `RunSession.Mode` plus
  `RestoreLastSession` skipping Code sessions (T15). Nothing binds to the Code session before T13.
  Follow-up 2026-12-19: the session work took `PromptViewModel.cs` to 820 lines and failed
  `ViewModelSizeTests` (800 max). The `@`-mention file-tree cache moved into
  `ViewModels/Prompt/MentionFileIndex` (with `MentionFileIndexTests`), bringing it to 799. All
  test projects (render tests included) pass.
- [x] T5 `IActivePromptResults`, with the follows-active consumers from T1 moved onto it
  (`OpenFilesViewModel`, the Explorer tree and node badges). Existing tests pass unchanged in Spec
  mode. _(R5.10)_
  _Done 2026-12-19._ `IActivePromptResults` is an `IPromptResultStore` whose `Files` is one stable
  collection: it mirrors the active store's changes and swaps contents with a single Reset on a switch,
  then raises `Switched`. DI hands it to `ExplorerTreeViewModel` (re-marks badges on the last folder
  walk, no re-read) and `OpenFilesViewModel` (re-points each open tab's `PendingChange`; listens to
  both sessions' reviews). `ExplorerViewModel`'s unused store field is gone. Tests in
  `AgentSessionsTests` (forwarding, badges, DI resolution); all existing tests pass unchanged.

## Phase B — The switch and the layout

- [x] T6 `MainToolbarViewModel`: mode properties, `SetModeCommand`, tooltip, `ShowStepper` /
  `ShowFileBreadcrumb`, `SpecBusy`. Tests. _(R1.2, R1.3, R1.5, R4.1, R6.2)_
  _Done 2026-12-19._ The toolbar takes `IWorkModeService` and `AgentSessions` as optional last
  parameters. `FileBreadcrumb` is the selected file tab's path segments, else the project name.
  `SpecBusy` follows the Spec prompt's `IsRunning` while in Code mode. Strings are in `Resources.cs`
  (`WorkMode_*`). `MainToolbarModeTests` runs over `PresentationHost`, a test host that builds the
  real Presentation DI graph over fakes.
- [x] T7 `WorkbenchLayoutViewModel` profiles: the Spec profile on the existing keys, the Code profile
  on `Layout.Shell.Code.*` with the Project / Agent / Terminal seed, `flow` unavailable in Code mode,
  and swaps ignored mid-drag. Tests. _(R4.3, R4.4)_
  _Done 2026-12-19._ `ShellLayoutSettingsKeys.For(mode)` gives each profile's keys. Both profiles
  are read at restore; a switch saves the outgoing one and applies the incoming one. `LeftTop` leaves
  out Flow in Code mode, and opening Flow from Code mode switches to Spec first. `BeginResize` /
  `EndResize` hold a switch until a splitter drag ends (the view calls them, T11).
  `LayoutProfileTests`.
- [x] T8 `WorkbenchDocumentsViewModel`: `VisibleDocuments`, step hidden not removed, the selection
  fallback, `CodeStartDocument`, `FocusRequested`. Tests. _(R3.2, R4.2, R4.5, R6.1, R6.4)_
  _Done 2026-12-19._ `SelectStep` (the frame navigating) does nothing in Code mode, so the flow
  moving on its own doesn't pull the step tab forward. A new `ShowStep` is for the user asking for a
  step (Back/Forward history, a spec file): it switches to Spec first. The start page is a
  `CodeStartDocument` that's only ever in `VisibleDocuments`. `WorkbenchDocumentsModeTests`.
- [x] T9 `CodeStartViewModel`: recent files and projects, Go to File, Ask the agent, Open folder,
  intro info bar. Tests. _(R2.3, R4.5, R7.2)_
  _Done 2026-12-19._ There is no saved file history, so recent files are the files opened this
  session (newest first, at most 8; a missing one is dropped when clicked). Recent projects come
  from `IRecentProjects`. Ask the agent opens the Agent window and raises `FocusPromptRequested`.
  `CodeStartViewModelTests`.
- [x] T10 Shortcuts and palette: `Ctrl+Shift+M`, `Alt+1`–`Alt+5` and `Alt+0` switching to Spec first,
  and the palette entry. Tests. _(R1.4, R4.6)_
  _Done 2026-12-19._ `ShellShortcutRouter` (Presentation) owns `Ctrl+Shift+M`, `Alt+1`–`Alt+5` and
  `Alt+0`; `ShellView` asks it first. A blocked step doesn't switch the mode. The palette's
  "Switch to Code mode" / "Switch to Spec mode" entry is a live entry, rebuilt each time the list is
  filtered. `ShellShortcutRouterTests`.
- [x] T11 Avalonia: `WorkModeSwitch` (accessible, keyboard, Minimal icons, busy dot), toolbar
  stepper/breadcrumb swap, `ToolStrip` filtering, `DocumentHost` bound to `VisibleDocuments`,
  `CodeStartView`, and focus handling. _(R1.2, R1.6, R4.1–R4.5, R6.4)_
  _Done 2026-12-19._ The switch is a two-segment radio group ("Work mode") with glyphs at Minimal
  density. The tool-window frames bind through their own `DataContext`, so a side with no window
  (Right after the Spec profile) no longer logs binding errors. Recent files on the start page show
  the path inside the project. The render walk (`CodeModeWalk.cs`, part of T24) covers the start
  page, a file tab, Minimal, dark and the way back to Spec.

## Phase C — The agent in Code mode

- [x] T12 `IActiveEditorContext.Selection`, plus `CodePromptBuilder` and `PromptContextChip` on the
  Code session's prompt. Tests. _(R5.1, R5.2)_
  _Done 2026-12-19._ `IActiveEditorContext` gains `FilePath`, `Selection` (`EditorSelection`),
  `SelectionChanged` and `SetSelection`; `ExplorerFileTabControl` reports the selection while it owns
  the context. `CodePromptBuilder` (pure) makes the file and selection chips (a selection is cut at
  8,000 characters) and puts a "Context:" block before the typed prompt. `PromptContextChipsViewModel`
  holds them; a removed chip stays removed until what it describes changes. `PromptViewModel.Context`
  is set only on the Code session. Tests: `CodePromptBuilderTests`, plus an end-to-end run in
  `AgentSessionsTests`.
- [x] T13 `AssistantPanelViewModel` bound through `AgentSessions.Active`. The tab flip only fires for
  the active session. Context chips in `ComposePanelControl`. Tests. _(R5.3, R5.8)_
  _Done 2026-12-19._ `Compose`, `Review` and `Context` follow `AgentSessions.Active` (the sessions
  parameter is optional, so the direct-construction tests are unchanged). Both stores are watched;
  only the shown one flips to Review. The chips sit above the prompt box, bound through their own
  `DataContext` so the Spec session logs no binding errors.
- [x] T14 Review and apply in Code mode: per-file accept/reject/edit, open-from-Review, apply through
  `ApplyOrchestrationService`, Undo, and enforced review through the Code session's
  `CodeReviewViewModel`. Tests, including AC-5. _(R5.3–R5.6)_
  _Done 2026-12-19._ `ITraceStore.RecordUntracedApply` pushes a stack entry with no spec folder;
  `UntracedTraceStore` (Core) wraps the shared store for the Code session's own
  `ApplyOrchestrationService`, which also records against the Code `RunSessionStore`. Review,
  accept/reject/edit and open-from-Review are the Code session's own `TutorialViewModel`. Tests:
  AC-5 in `AgentSessionsTests`, and `TraceStoreTests.CodeApply_IsUntraced_AndUndoPopsItFirst`.
- [x] T15 History: record `RunSession.Mode`, and show a "Code" chip in `HistoryView`. _(R5.7)_
  _Done 2026-12-19._ `RunSessionStore` takes the mode (default Spec) and writes it on every run;
  `RestoreLastSession` restores only its own mode's Build runs. `HistorySessionRow.IsCodeMode` drives
  the chip. Fork/Rerun goes through the Agent panel, so it lands in the active session.
- [x] T16 Spec pipeline regression tests: a Code-session result leaves the Build review, the Test
  step's agent-finished tasks, the trace and Verify untouched. _(R5.9, AC-8)_
  _Done 2026-12-19._ `SpecPipelineIsolationTests` (three tests over the real service graph), plus
  `RunSessionStoreTests.CodeRuns_AreMarked_AndNotRestoredIntoTheSpecSession`.

## Phase D — Bridges between the modes

- [x] T17 `ChatSpecSeed`, plus `AgentSession.Prompts` / `ChangedFiles` (undone applies dropped).
  Tests. _(R8.2)_
  _Done 2026-12-19._ The prompts and changed files live on `AgentChatLog` (`AgentSession.Chat`, Code
  session only) rather than on `AgentSession` itself; `ChatLoggingApplyService` decorates the Code
  session's apply service to record applies, undos and revert-alls. `ChatSpecSeedTests`, `AgentChatLogTests`.
- [x] T18 `ISpecStepNavigator.StartNewSpec`, and `TurnIntoSpecCommand` on the Agent panel and the
  palette, with the confirm-before-replace. No auto-draft. Tests, including AC-9. _(R8.1–R8.5)_
  _Done 2026-12-19._ `StartNewSpec` raises `NewSpecRequested`; `SpecStepViewModel` fills the card and
  refuses while drafting. The Code prompt now starts on the open project (it had an empty working
  directory, which AC-9 caught). `TurnIntoSpecTests`.
- [x] T19 Core: `IWorkingTreeSnapshot` (`git stash create` / numstat / untracked, plus the non-git
  save-tracking fallback), `TaskFileResolver`, and `ITraceStore.RecordManual`. Tests against a
  temporary repo. _(R9.2, R9.6.3, R9.9)_
  _Done 2026-12-19._ Refs are `git:<sha>@<ticks>` or `time:<ticks>`. Deviation: outside git, or when
  the snapshot commit was collected, changes are the files written since the start (2 s clock
  slack), counted as all lines added. Manual trace entries use `manual-<id>` and stay off the Undo
  stack. `WorkingTreeSnapshotTests`, `TaskFileResolverTests`, `TraceStoreTests.RecordManual_*`.
- [x] T20 `ManualTaskService`: start (resolve and open files, snapshot, switch), per-folder
  persistence and reload, one task at a time, Stop, Back to spec, and Mark done (review gate, tick
  through `MarkTasksDoneAsync`, trace, switch back, R9.7 message). Tests. _(R9.1–R9.8)_
  _Done 2026-12-19._ The review gate follows the Code session's `CodeReview.IsEnforced`, putting the
  changes in the Code session's review and waiting until every file is ticked. `ManualTaskServiceTests` (7).
- [x] T21 `EditByHandCommand` on checklist rows, Flow-tree task rows and the Build task list;
  `ManualTaskBarViewModel`; the toolbar badge; the task chip in `CodePromptBuilder`. Tests.
  _(R9.1, R9.3, R9.5)_
  _Done 2026-12-19._ One `EditByHandCommand` (task ID parameter) on `ManualTaskBarViewModel`, exposed
  as `ManualTask` on `SpecStepViewModel`, `BuildStepViewModel` and `FlowTreeViewModel`; rows carry
  `TaskId` (`SpecChecklistRow`, `FlowTreeNode`). The palette offers it for the Build step's next
  task. `OpenFilesViewModel.FileSaved` refreshes the count. `ManualTaskBarTests`, `SpecChecklistBuilderTests`.
- [x] T22 Avalonia: `ManualTaskBar`, the Turn into a spec button, and the Edit code by hand buttons.
  _(R8.1, R9.1, R9.3)_
  _Done 2026-12-21._ `ManualTaskBar` docks above `DocumentHost`; Turn into a spec sits above the
  Agent panel's tabs; pencil buttons on the Spec checklist, Flow tree (a button click no longer
  activates the row) and Build task rows; a ✎ badge on the Spec segment while a task is going. The
  bridge checkpoints in `CodeModeWalk` (part of T24) approve the fixture's `todo` spec first, since
  Edit code by hand needs Build's gate open.

## Phase E — Explain, verify, document

- [x] T23 Wording: `Resources.cs` strings (including the bridges'), the "How Paarde works" line and
  its "Try Code mode" link, and the `StaleWordingTests` additions. _(R1.5, R7.1, NFR-5)_
  _Done 2026-12-21._ The bridge buttons, task bar and busy dot now take their text from `Resources.cs`
  through static properties (`x:Static`) instead of XAML literals. "file(s) changed" became
  "No files changed yet" / "1 file changed" / "N files changed". `HowItWorksViewModel` gets
  `CodeModeLine` and `TryCodeModeCommand` (hidden without an `IWorkModeService`). `StaleWordingTests`
  bans "Editor-focused", "Wizard mode" and "Vibe". `HowItWorksViewModelTests`, `ManualTaskBarTests`.
- [x] T24 Render tests: `CodeModeWalk` with no binding errors, a switch-time assertion, the two
  bridges, and the README generator's `code-mode.png`. _(AC-1, AC-7, AC-9, AC-10, NFR-2)_
  _Done 2026-12-21._ NFR-2's 100 ms holds for a switch once both modes' views exist (Code → Spec →
  Code); the first switch also builds the start page and Agent panel (~100 ms headless), so it gets
  a 250 ms guard. A new "agent result" checkpoint lands a Code-session proposal on the open file:
  diff gutter, Agent panel on Review, nothing in the Spec session's store, and no ghost-text call.
  That last check found a bug: text pushed into `CodeEditor` from the bound view model (a file load,
  an agent proposal) started the ghost-text debounce, so every proposal cost an agent call and the
  status bar showed "Claude is thinking…". `TextEditorExtensions` now sets bound text through
  `CodeEditor.SetSourceText`, which doesn't count as typing. `ReadmeScreenshots` adds
  `code-mode.png` (Program.cs with a proposal, Agent panel on Review), with the project's parent
  path cut from the header so it reads `todo-cli/Program.cs`.
- [x] T25 Docs: ADR 9 (amends ADR 5), ARCHITECTURE, README section and screenshot, ROADMAP Epic 42.
  _(R7.3)_
  _Done 2026-12-21._ `docs/adr/0009-two-work-modes.md` records one shell with two arrangements,
  the separate agent sessions, and why this isn't Epic 26's switch again. ADR 5 and the ADR index
  point at it. ARCHITECTURE gets an agent-sessions bullet under Runtime shape and a Work modes
  bullet. `Paarde/README.md` gets a Code mode section (layout, start page, agent, both bridges), the
  `Ctrl+Shift+M` row and a line in How it works. The root README gets a short paragraph. Both show
  `docs/images/code-mode.png` from `ReadmeScreenshots`, and only that image was copied, so the
  others are unchanged. ROADMAP gets Epic 42 and item 38 in the execution order.
- [x] T26 Manual pass through AC-1 to AC-11 in the running app, with results recorded here. _(all)_
  _Done 2026-12-22._ The real-CLI checks of AC-2 and AC-9 were signed off. The Undo staging
  follow-up below is fixed: see ROADMAP Epic 42.
  _Pass 2026-12-21, scripted; the real-CLI checks of AC-2 and AC-9 are still open._ Passenger's
  app tools need Avalonia 12, so they can't drive Paarde (11.3). The pass is
  `CodeModeManualPass`, an opt-in render test over the real shell. Clicks and keys go through the
  window's input, and each confirmation dialog is answered on screen. It runs twice over one
  settings folder (`PAARDE_RENDER_APPDATA`), so AC-4 and AC-11 get a real restart. It has 72
  checks, and it also fails on any binding error or agent call. Every check passes:
  - **AC-1** A fresh project opens in Spec mode. A click on Code hides the stepper, the step tab and
    Flow, puts Project on the left and Agent on the right, and shows the start page.
  - **AC-2** (the agent stood in for) The open file and the selected method are chips. The proposal
    shows in the gutter and in Review. Apply writes it, Undo restores it, and the Spec store stays
    empty.
  - **AC-3** An unsaved edit, a pending Build review and a running `top` all survive
    Spec → Code → Spec, on the same step and spec.
  - **AC-4** After the restart A opens in Code mode and B in Spec mode, both ways.
  - **AC-5** With review Required, Apply is blocked until the file is ticked.
  - **AC-6** `Ctrl+Shift+M` works both ways. `Alt+2` lands on the Spec step in Spec mode.
  - **AC-7** `CodeModeWalk` passes.
  - **AC-8** After a Code-mode apply that claims T3, the Build review of Program.cs is unchanged
    and the Test step lists nothing from that run.
  - **AC-9** (the agent stood in for) Both prompts and the file fill the describe card. Nothing is
    drafted, and the chat is kept.
  - **AC-10** Edit code by hand on T2, save, then Mark done: T2 is ticked, `trace.json` lists
    Program.cs for T2, and Paarde is back on the Spec step.
  - **AC-11** The T3 task bar survives a switch and the restart. Stop leaves T3 open and untraced.

  Fixed along the way:
  - *Turn into a spec* and *Back to spec* left a file tab from Code mode in front of the Spec step,
    because the flow was already on the Spec step and `GoTo` didn't navigate. `SpecStepNavigator`
    now selects the step tab (`TurnIntoSpecTests`).
  - Code mode's layout closing the bottom panel logged a binding error on `Bottom.ToggleCommand`.
    The panel now binds `HideBottomCommand`.
  - A new result replacing a selected Review file logged a `ListBox` index error.
    `TutorialViewModel` now clears the selection before the list.
  - `DialogService` shows dialogs on `App.MainWindow` explicitly, so headless tests can answer them.

  Found and left alone: with *Stage applied files in git* on, Undo restores the working tree but
  leaves the applied version staged. This isn't specific to Code mode, so it goes to the ROADMAP.
