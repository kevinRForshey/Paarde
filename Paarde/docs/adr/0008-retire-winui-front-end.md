# 8. The WinUI 3 front end is retired

**Status:** Accepted, 2026-12-17. Supersedes [ADR 3](0003-two-front-ends-winui-preview.md).

## Context

`Paarde.WinUI` was a native Windows front end over the shared view models, shipped as a preview
([ADR 3](0003-two-front-ends-winui-preview.md)). It never caught up with the spec-driven flow
(tasks W1–W4 in `specs/sdd-workflow/tasks.md`), and every UI feature since has been built in
Avalonia first. It could only be built on Windows, so it cost a Windows CI job for its build,
smoke run and FlaUI tests, plus a separate release job, while the Avalonia build already runs on
Windows with the full workflow.

## Decision

- Remove `Paarde.WinUI`, `Paarde.WinUI.UiTests` and `Paarde.Windows.slnx`.
- Avalonia is the only front end. `Paarde.slnx` is the only solution, and CI and releases build
  only it.
- Keep `Paarde.Presentation` free of any UI framework ([ADR 2](0002-ui-free-presentation.md)):
  that rule is what keeps view models testable, not only what allowed a second front end.

## Consequences

- Releases ship the four Avalonia builds (win-x64, linux-x64, osx-x64, osx-arm64) and no WinUI
  preview zip.
- The Windows CI job still runs, building and testing `Paarde.slnx`, because the PTY, process-kill
  and `cmd.exe` paths differ most there.
- Specs and roadmap notes written while WinUI existed (for example `specs/winui-frontend/`) are
  left as history. Their WinUI tasks are no longer planned.
- The WinUI code stays in git history if a native Windows front end is wanted again.
