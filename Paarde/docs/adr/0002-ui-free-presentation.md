# 2. View models live in a UI-free Presentation library

**Status:** Accepted, 2026-11-09 (ROADMAP Epic 30, `specs/presentation-extraction/`)

## Context

A WinUI 3 front end was planned next to the Avalonia one. The view models, settings and runner
services lived inside `Paarde.Avalonia` and used Avalonia types directly (dispatcher, theme
variants, `InfoBar` severities, `Frame`-style navigation). Copying them into a second front end
would have meant two copies of every behavior and every bug fix.

## Decision

Move the view models, contracts, settings and runner services into **`Paarde.Presentation`**, a
class library that references no UI framework. Each Avalonia dependency was replaced with a small
abstraction that maps one-to-one onto WinUI 3:

| Abstraction | Avalonia | WinUI 3 |
|---|---|---|
| `IUiDispatcher` / `IUiTimer` | `Dispatcher.UIThread`, `DispatcherTimer` | `DispatcherQueue` |
| `NotificationSeverity` | FluentAvalonia `InfoBarSeverity` | `InfoBarSeverity` |
| `AppTheme` | `ThemeVariant` | `ElementTheme` |
| `INavigationService` (by view-model name) | page host in the shell | `Frame` |
| `IWindowAppearanceService` | window chrome | window chrome |

`PresentationAssemblyReferenceTests` fails if Presentation picks up an Avalonia assembly.

## Consequences

- Behavior is tested once, in `Paarde.Presentation.Tests`, against fakes of every contract. That
  is where most of the test coverage is (90% floor in CI).
- Front ends are thin: views, bindings and platform services.
- New view-model code can't reach for a UI type, so some UI concerns (focus, scrolling) need a
  property or event on the view model for the view to act on.
