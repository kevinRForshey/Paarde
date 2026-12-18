# 3. Two front ends; WinUI 3 ships as a preview

**Status:** Superseded by [ADR 8](0008-retire-winui-front-end.md), 2026-12-17. Was accepted
2026-12-08; builds on [ADR 2](0002-ui-free-presentation.md).

## Context

`Paarde.WinUI` (Epic 31, 2026-11-10) is a native Windows front end over the same view models,
chosen partly for its licensing terms. It only builds on Windows, in `Paarde.Windows.slnx`. Most
development happens on Linux, so new UI work (Epic 36's spec phases, Tools menu, Test-step task
confirmation) is built and tested in Avalonia first. The view-model side is shared, but the WinUI
views for that work (tasks W1–W4 in `specs/sdd-workflow/tasks.md`) aren't done yet.

## Decision

- **Avalonia is the reference front end.** A feature is done when it works there.
- **WinUI is labelled "preview"** in the README, the release asset name
  (`Paarde-WinUI-preview-<version>-win-x64.zip`) and the release notes until it catches up with
  the current feature set.
- WinUI catch-up work is tracked as explicit tasks in each spec, not left implicit.

## Consequences

- Release notes are honest about which download has the full workflow.
- Windows users who want everything use the Avalonia build, which also runs on Windows.
- The preview label comes off when W1–W4 are done and verified on Windows.
- Warnings-as-errors applies to the WinUI projects too ([ADR 6](0006-error-handling-policy.md)).
  They can't be built on Linux, so a WinUI warning shows up in the Windows CI job, not locally.
