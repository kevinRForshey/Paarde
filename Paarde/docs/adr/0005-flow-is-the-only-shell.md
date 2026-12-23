# 5. The guided flow is the only shell; interface modes are removed

**Status:** Accepted, 2026-12-08 (`specs/sdd-workflow/` R8). Supersedes ROADMAP Epic 26
(interface modes). Amended by [ADR 9](0009-two-work-modes.md): Code mode is a second
arrangement of this one shell, chosen per project from the toolbar.

## Context

Epic 26 added an **InterfaceMode** setting: a guided flow (Epic 35) next to an "Editor-focused"
IDE-style shell. Each page had to handle both modes, the settings page explained the difference,
and new users had to choose between two ways of working before knowing either. The aim of
Epic 36 was to make spec-driven development "very clear and very easy", and a second shell
worked against that.

## Decision

- The flow (Project → Spec → Build → Test → Save) is the only shell. Paarde opens on it, resuming
  at the Spec step when the last project folder still exists.
- Explorer, Terminal, History, Settings and the full task editor become **tools pages**, behind a
  **Tools ▾** menu on the rail, with a "← Back to <step>" button.
- Requirements, Design and Tasks are phases *inside* the Spec step, not extra top-level steps,
  so the rail stays at five.
- The `InterfaceMode` setting and every mode branch were deleted. The old settings key is removed
  on first start (`LegacySettings`).

## Consequences

- One path to learn and to test. `StaleWordingTests` guards against references to removed pages.
- Power users lose the IDE-first layout. The tools pages are a click away, but the app no longer
  opens on Explorer.
- New features add a step's sub-phase or a tool, not a new mode.
