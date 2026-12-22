# Requirements — Code mode (a traditional editing mode beside Spec mode)

## Status

Draft, 2026-12-19 (proposed Epic 42 in `ROADMAP.md`). Builds on the tool-window shell
(`specs/tool-window-shell`, Epic 40) and enforced code review (Epic 37). Partly supersedes
[ADR 5](../../docs/adr/0005-flow-is-the-only-shell.md). Not yet reviewed or approved.

**Goal.** Paarde has one way of working: the guided spec-driven flow (Project → Spec → Build → Test
→ Save). That is the right path for a feature. It is too much for a one-line fix, a refactor done
by hand, or a question to the agent about the open file. This epic adds a second, familiar way of
working, **Code mode**: an editor-first IDE layout in which the user edits files directly and asks the
agent for changes in free-form chat. There are no specs and no approval gates. Spec mode stays as it
is, and a single toolbar switch moves between the two without losing work.

```
 ┌ toolbar ──────────────────────────────────────────────────────────────────┐
 │ [PA] paarde ▾  main ▾  │ [ Spec | Code ] │  ①Project ②Spec ③Build …  ▶ ■ │  Spec mode
 │ [PA] paarde ▾  main ▾  │ [ Spec | Code ] │  Program.cs › Main        ▶ ■ │  Code mode
 └───────────────────────────────────────────────────────────────────────────┘
```

Decided by the user on 2026-12-19:
- **What Code mode is:** editor first. The Project tree, file tabs and Terminal take the centre. The
  agent works from free-form prompts with no spec or approval gates, and its changes show as
  reviewable diffs in the editor.
- **How to switch:** a two-segment **Spec | Code** switch in the main toolbar, plus `Ctrl+Shift+M`
  and command-palette entries. Switching keeps open files, the terminal and the agent session.
- **Bridges between the modes** (added on review, 2026-12-19): **Turn chat into a spec** (a Code-mode
  conversation seeds a new spec) and **Edit this task's code by hand** (a spec task is worked on in
  Code mode, then ticked and traced).
- **What is remembered:** the mode per project folder. A project opened for the first time starts in
  Spec mode.
- **Process:** this spec first. The user reviews it before any code changes.

## Context and current state

Read from the code on 2026-12-19:

- **The shell** (`ShellView.axaml`, Epic 40) already has the pieces of an IDE: a main toolbar
  (`MainToolbarViewModel`), tool-window strips (`ToolWindowCatalog`: Flow, Project, Spec files,
  Changes, Terminal, Build, Run, Problems, Agent, History), a centre of tabs
  (`WorkbenchDocumentsViewModel`) with file tabs, LSP, ghost text and split groups, a bottom panel
  and a status bar. All of it is arranged around the wizard. The step page is a pinned first tab
  (`WorkbenchDocumentsViewModel.Step`), and the toolbar's stepper (`FlowRailViewModel`) drives
  `FlowCoordinator`.
- **The agent panel** (`AssistantPanelViewModel`, shown as "Agent") wraps `PromptViewModel` and
  `TutorialViewModel`. `PromptViewModel` has no dependency on specs. The flow prefills it through
  `IPromptLauncher`. A finished run becomes a tutorial of proposed file changes. These show in the
  Review tab and, through `OpenFileTabViewModel.PendingChange`, as a diff gutter on an open file tab.
- **Applying changes** goes through `ApplyOrchestrationService` (backups, apply history, Undo), and
  enforced review (`IReviewPolicyProvider`, Epic 37) can require per-file ticks before apply.
- **Layout** is persisted by `WorkbenchLayoutViewModel` under `Layout.Shell.*` keys (which window is
  open on each side, sizes).
- **Per-folder memory** has a precedent: `FlowSettingsKeys.LastSpecByFolder` maps project folder to
  value.
- **The old interface switch** (Epic 26, `specs/interface-mode`) was removed by ADR 5. Its settings
  key `Interface.Mode` is still deleted at start-up (`LegacySettings.RemovedKeys`). It was a
  Settings-only choice that needed a restart, and every page had to handle both modes. That is what
  this epic must avoid.
- `StaleWordingTests` bans "Assistant", "Compose" and "Prompt page" in UI strings. `FlowNamingTests`
  fixes the step names.
- `Ctrl+Shift+M` is not bound (`ShellShortcuts`).

## Goals

- Let a user who wants to *just code* do so in Paarde, with the agent as a helper rather than a
  process.
- Keep Spec mode exactly as it is when the switch is set to Spec.
- Make the switch obvious, instant and safe. Nothing is lost, nothing restarts, and it's clear which
  mode is on.
- Let work move between the modes: a chat that grew into a feature becomes a spec, and a spec task
  that is quicker to write by hand can be done by hand without leaving the spec's record.
- Reuse the existing shell, editor, agent panel and apply pipeline. Don't build a second shell.

## Non-goals

- A different theme, density or toolbar per mode.
- A Code-mode equivalent of the Test and Save steps. The existing Build, Run, Problems and Changes
  tool windows cover them.
- Changing how Spec mode works, apart from the switch itself and the tool windows it hides.
- Agent autonomy beyond what the Agent panel does today (no auto-apply, no multi-step agent loop).

## Requirements

### R1 — The mode and its switch

- **R1.1** Paarde has two work modes, **Spec** and **Code**. Exactly one is active at any time.
- **R1.2** The main toolbar shows a two-segment switch labelled **Spec** and **Code**, left of the
  stepper, at every toolbar density. The active segment is drawn selected. At the Minimal density
  the labels become icons with the same tooltips.
- **R1.3** Clicking the inactive segment switches mode. Clicking the active one does nothing.
- **R1.4** `Ctrl+Shift+M` toggles the mode. The command palette lists "Switch to Code mode" or
  "Switch to Spec mode", whichever applies.
- **R1.5** The switch's tooltip says what each mode is for, in one sentence each: "Spec: plan a
  feature as requirements, design and tasks, then build it step by step." and "Code: edit files
  directly and ask the agent for changes."
- **R1.6** The switch has an accessible name ("Work mode") and each segment exposes its selected
  state to screen readers. It can be reached and operated with the keyboard alone.

### R2 — Remembering the mode

- **R2.1** The mode is saved per project folder whenever it changes.
- **R2.2** Opening a project restores its saved mode. A folder with no saved mode opens in Spec
  mode.
- **R2.3** With no project open, the switch is enabled, and Code mode shows an open-a-folder start
  page (R4.5).
- **R2.4** The new setting uses a new key. The removed `Interface.Mode` key stays in
  `LegacySettings.RemovedKeys` and is never read.

### R3 — Spec mode

- **R3.1** In Spec mode the shell is the one Epic 40 shipped: stepper, Flow tool window, pinned step
  tab, Back/Next bar.
- **R3.2** Returning to Spec mode restores the flow where it was left: the step, the selected spec
  and phase, the Build step's unapplied review and the Test step's results.

### R4 — Code mode layout

- **R4.1** In Code mode the toolbar shows no stepper. In its place it shows the active file's
  breadcrumb, or the project name when no file is open. The project badge, branch, run
  configuration, Run/Debug/Stop, Search and Settings stay.
- **R4.2** The pinned step tab and the Back/Next bar are hidden. File tabs and tool-page tabs stay
  open.
- **R4.3** The Flow tool window is hidden from the strips. Project, Spec files, Changes, Terminal,
  Build, Run, Problems, Agent and History stay available.
- **R4.4** Code mode keeps its own layout: which tool window is open on each side and the sizes. The
  first time a project enters Code mode, Project is open on the left, Agent on the right and
  Terminal at the bottom.
- **R4.5** With no file tab open, the centre shows a start page with the recent files, Go to File
  (`Ctrl+P`), Ask the agent (focuses the Agent prompt) and, with no project open, Open folder and the
  recent projects.
- **R4.6** Shortcuts that only make sense in the flow act sensibly in Code mode. `Alt+1`–`Alt+5`
  (go to step) and `Alt+0` (Flow) switch to Spec mode first, then do what they do there.
  `Ctrl+Enter` sends the Agent prompt when it has focus.

### R5 — The agent in Code mode

- **R5.1** The Agent panel takes free-form prompts. The prompt carries no spec, phase or task
  context, except the removable task chip while a task is being edited by hand (R9.5).
- **R5.2** The prompt includes the active file and the selection, if any, as context, shown as
  removable chips above the input. `@` mentions add more files, as today.
- **R5.3** A finished run's proposed changes show in the Agent panel's Review tab and as a diff
  gutter on each affected file's tab. A file that isn't open can be opened from the Review tab.
- **R5.4** The user accepts or rejects changes per file, and can edit the proposed text first, as in
  the Build step's review.
- **R5.5** Applying goes through `ApplyOrchestrationService`, with backups, apply history and Undo.
- **R5.6** Enforced code review (Epic 37) applies in Code mode exactly as in Build. With Required or
  Super strict, a file can't be applied until it is ticked, and the review questions are asked.
- **R5.7** Each Code-mode run is recorded in History, marked as a Code-mode session, with its prompt
  and the files it changed.
- **R5.8** Each mode has its own agent session: prompt, live output, last result and proposals. The
  Agent panel shows the active mode's session. Both survive mode switches.
- **R5.9** A Code-mode run never becomes the Build step's result on its own. Only the explicit
  **Mark done** of R9.6 ticks a task from Code mode. It doesn't appear in the Build
  review, the Test step's "tasks the agent finished", the spec trace or the Verify evidence. A
  Spec-mode result doesn't appear in Code mode's review either.
- **R5.10** Code mode's diff gutters on file tabs show Code-mode proposals only. Spec mode's show
  that mode's proposals, as today.

### R6 — Switching safely

- **R6.1** Switching never closes a file tab, discards unsaved edits, stops a terminal, a running
  program or an agent run, or discards unapplied proposals.
- **R6.2** If a Spec-mode agent run is in progress, switching to Code mode is allowed. The toolbar's
  Spec segment shows a busy dot until the run ends.
- **R6.3** Switching takes no confirmation dialog.
- **R6.4** After a switch, keyboard focus goes to the active document. If there is none, it goes to
  the start page (Code) or the step page (Spec).

### R7 — Explaining the two modes

- **R7.1** The "How Paarde works" card on the Project step gains one line about Code mode and points
  at the switch.
- **R7.2** The first time a user enters Code mode, a dismissible info bar on the start page says
  what Code mode does and does not do: no specs and no gates, and changes are still reviewed before
  they're applied. It is not shown again once dismissed.
- **R7.3** README and ARCHITECTURE describe both modes. A new ADR records that ADR 5's
  "the flow is the only shell" is amended: one shell, two arrangements of it.

### R8 — Turn chat into a spec

- **R8.1** In Code mode, the Agent panel has a **Turn into a spec** action. The command palette lists
  it as "Turn chat into a spec". It is enabled once the Code session has at least one prompt.
- **R8.2** It switches to Spec mode and opens the Spec step's describe card, as **+ New spec** does,
  with the feature description filled in from the chat:
  - **R8.2.1** the user's prompts, in order, as a bulleted "What was asked" list;
  - **R8.2.2** the files the session's applied changes touched, as a "Files involved" list;
  - **R8.2.3** a suggested spec name made from the first prompt.
- **R8.3** Nothing is drafted automatically. The user edits the description and starts the draft as
  usual, or cancels.
- **R8.4** The Code session is left as it was: its conversation, applied changes and pending
  proposals stay. Cancelling the describe card only clears the card.
- **R8.5** If a spec is being drafted, or the describe card already has text, the action asks before
  replacing it.

### R9 — Edit a task's code by hand

- **R9.1** An open task in an approved task list offers **Edit code by hand**: on the Spec step's
  task checklist, the Flow tool window's task rows and the Build step's task list. The command palette
  offers it for the selected task.
- **R9.2** It switches to Code mode and opens the task's files: the files `trace.json` records for
  the task, otherwise the existing project files the task text names in backticks. If there are none,
  the Project window opens instead.
- **R9.3** While a task is being edited by hand, Code mode shows a **task bar** above the editor:
  "Working on T6: <task text>", with **Mark done**, **Back to spec** (switches to Spec mode and leaves
  the task open) and **Stop** (ends the hand edit and leaves the task open). The toolbar's Spec
  segment shows a task badge.
- **R9.4** One task at a time. Starting another asks first if the current one has changes.
- **R9.5** While the task bar shows, an agent prompt in Code mode carries a removable chip with the
  task's text and its requirement IDs.
- **R9.6** **Mark done** lists the files changed since the hand edit started. It then:
  - **R9.6.1** asks for per-file ticks first when code review is Required or Super strict (Epic 37);
  - **R9.6.2** ticks the task in `tasks.md` through the same path as the Test step's Mark done;
  - **R9.6.3** records the changed files in `trace.json` for the task as manual entries, so trace,
    change impact and Verify see them;
  - **R9.6.4** switches to Spec mode at the Spec step with the task shown ticked.
- **R9.7** If the task no longer exists in `tasks.md` or is already ticked, Mark done says so and
  changes nothing.
- **R9.8** A hand edit in progress survives mode switches and restarts. It is saved per project
  folder until Mark done or Stop.
- **R9.9** Files changed by Code-mode agent runs while the task bar shows count as changed by the
  task (R9.6). Undo of such an apply removes them again.

## Non-functional requirements

- **NFR-1** All mode logic lives in `Paarde.Presentation`. The Avalonia layer only binds to it.
  `PresentationAssemblyReferenceTests` still passes.
- **NFR-2** A switch completes in under 100 ms on the render-test machine. No view is rebuilt and no
  file is re-read from disk.
- **NFR-3** There is one shell. Pages don't branch on the mode. Only the shell-level view models
  (toolbar, layout, documents, Flow tree, shortcuts, start page) know the mode exists.
- **NFR-4** `Paarde.slnx` builds with 0 warnings and test pass counts don't drop. New logic is
  covered to the 90% floor.
- **NFR-5** UI wording passes `StaleWordingTests`. The modes are only ever called "Spec mode" and
  "Code mode", never "Editor-focused", "Wizard" or "Vibe".

## Acceptance criteria

- **AC-1** A fresh project opens in Spec mode with the stepper visible. Click **Code**: the stepper,
  the step tab and the Flow window disappear, Project and Agent open, and the start page shows.
- **AC-2** In Code mode, open `Program.cs`, select a method, ask the agent to "rename this method to
  Run". The proposed diff shows in the editor gutter and in Review. Accepting it writes the file, and
  Undo restores it.
- **AC-3** With an unsaved edit in a file tab, a Spec-mode Build review pending and a terminal
  running `top`, switch Spec → Code → Spec. The edit, the review and the terminal are all intact,
  and the flow is on the same step and spec.
- **AC-4** Set project A to Code and project B to Spec. Restart Paarde, open A (Code), switch to B
  (Spec), and back to A (Code).
- **AC-5** With review set to Required, a Code-mode proposal can't be applied until its file is
  ticked.
- **AC-6** `Ctrl+Shift+M` toggles the mode. In Code mode `Alt+2` lands on the Spec step in Spec
  mode.
- **AC-7** The render tests walk Code mode (start page, file tab, Agent review) with no binding
  errors, and a README screenshot `code-mode.png` is produced.
- **AC-8** After a Code-mode run changes a file, the Build step still shows the previous Spec-mode
  review, and the Test step lists no tasks from the Code-mode run.
- **AC-9** Chat twice in Code mode, apply one change, then choose Turn into a spec. Spec mode opens
  the describe card with both prompts and the changed file listed, and nothing is drafted until the
  user starts it.
- **AC-10** On an approved spec, choose Edit code by hand on T2. Code mode opens T2's files with the
  task bar. Edit and save a file, choose Mark done: T2 is ticked in `tasks.md`, `trace.json` lists the
  file for T2, and Paarde is back on the Spec step.
- **AC-11** Start a hand edit, switch modes, restart Paarde: the task bar is still there. Stop: the
  task is still open.
