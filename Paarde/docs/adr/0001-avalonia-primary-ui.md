# 1. Avalonia is the primary UI framework

**Status:** Accepted, 2026-10-01 (ROADMAP Epic 1, T1.1.1)

## Context

Paarde started as a WinUI 3 Template Studio app (`net7.0-windows`). It could only be built and
run on Windows, and the main development machine is Linux. Claude Code users work on all three
desktop platforms.

## Decision

Build the app on **Avalonia 11** with FluentAvalonia for a Fluent look. The WinUI project was
removed; its history stays in git.

## Consequences

- One codebase runs on Linux, macOS and Windows, and CI builds and tests it on Linux and Windows.
- Avalonia draws its own controls, so the app looks the same everywhere but doesn't use each
  OS's native widgets.
- Headless rendering (Avalonia.Headless + Skia) makes UI smoke tests possible in CI without a
  display (`Paarde.Avalonia.RenderTests`).
- A native Windows front end later needed its own decision: [ADR 3](0003-two-front-ends-winui-preview.md).
