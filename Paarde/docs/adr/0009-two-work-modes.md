# 9. One shell, two work modes: Spec and Code

**Status:** Accepted, 2026-12-21 (`specs/code-mode/` R7.3, ROADMAP Epic 42). Amends
[ADR 5](0005-flow-is-the-only-shell.md).

## Context

[ADR 5](0005-flow-is-the-only-shell.md) made the guided flow (Project → Spec → Build → Test → Save)
the only shell and deleted Epic 26's `InterfaceMode` setting. That setting asked new users to pick
between two shells before they knew either. Every page had to handle both, and changing it needed a
restart.

The flow suits a feature. It is too much for a one-line fix, a refactor done by hand, or a question
to the agent about the open file. Since Epic 40 the shell has tool windows, file tabs, a toolbar and
a status bar, so it already has every part of an editor-first layout. It just arranges them around
the step page.

## Decision

- Paarde has two **work modes**, **Spec** and **Code**, chosen with a **Spec | Code** switch in the
  main toolbar, `Ctrl+Shift+M`, or the command palette. A project opens in the mode it was last
  left in. A project that has never been opened starts in Spec mode.
- There is still **one shell**. Code mode arranges that shell differently: the stepper becomes
  the file breadcrumb, the step tab and the Back/Next bar are hidden but stay alive, the Flow
  tool window leaves the strips, and the layout uses its own profile. Only the shell-level view
  models (toolbar, layout, documents, shortcuts, palette, start page, Agent panel) know about the
  mode, through `IWorkModeService`. Pages never branch on it.
- Each mode has its own **agent session** (`AgentSessions.Spec` / `.Code`). The Spec session is
  the same set of singletons the spec pipeline already used. So a Code-mode run can't become a
  Build result, tick a task, or show up in the trace or in Verify, and that holds by construction,
  not because every consumer filters.
- Work moves between the modes only through two explicit bridges: **Turn into a spec** (a chat
  seeds the describe card) and **Edit code by hand** (a spec task is worked in Code mode, then
  ticked and traced at **Mark done**).

ADR 5's rules still hold for Spec mode: Requirements, Design and Tasks are phases inside the Spec
step, and Explorer, Terminal, History and Settings are tools, not steps.

## Why this is not Epic 26 again

| Epic 26 `InterfaceMode` | Work modes |
|---|---|
| A setting, changed in Settings | A toolbar switch, one click or `Ctrl+Shift+M` |
| Needed a restart | Instant. No view is rebuilt and nothing is re-read (NFR-2, 100 ms) |
| One global choice | Remembered per project folder |
| Every page handled both modes | Pages don't know the mode exists |
| A second shell | One shell, two arrangements of it |

New users still start in Spec mode, so ADR 5's single first path stays. Code mode is one line on
the "How Paarde works" card for when they want it.

## Consequences

- There are two layouts to test. The render walk (`CodeModeWalk`) covers Code mode alongside the
  Spec walk, and the switch time is checked there.
- The agent's singletons were split into two sessions. A new consumer of results has to choose:
  the Spec store (`IPromptResultStore`, for spec work) or `IActivePromptResults`, which follows
  the mode. Backups and apply history stay shared, so **Undo last apply** undoes the newest apply
  from either mode.
- Code-mode applies aren't traced to a spec. Hand edits on a spec task are traced once, at Mark
  done, from a working-tree snapshot, so edits made outside Paarde count too.
- "Spec mode" and "Code mode" are the only names. `StaleWordingTests` bans "Editor-focused",
  "Wizard mode" and "Vibe". The removed `Interface.Mode` key is still deleted at start-up and never
  read. The new setting is `WorkModeByFolder`.
- New features still go in as a step's sub-phase or a tool (ADR 5). They don't add a third mode.
