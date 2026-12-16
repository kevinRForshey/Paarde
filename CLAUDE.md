# Paarde

Desktop app that wraps the Claude Code CLI: prompt → Claude response → step-by-step tutorial → user
reviews/edits/selectively applies file changes. Two front ends over shared view models.
All code lives in `Paarde/`; run every command below from there.

## Projects

```
Paarde.Core           domain: CLI runner, response parser, diff builder, apply service, stores
Paarde.Presentation   UI-agnostic view models (CommunityToolkit.Mvvm), DI via AddPaardePresentation()
Paarde.Avalonia       cross-platform front end (Avalonia 11 + FluentAvaloniaUI)
Paarde.WinUI          Windows-only front end (WinUI 3, Monaco in WebView2), x64/ARM64 only
*.Tests               xunit v2 (VSTest runner); Paarde.WinUI.UiTests = FlaUI smoke tests
```

Dependency rule: Core ← Presentation ← {Avalonia, WinUI}. `Paarde.Presentation` must never reference
Avalonia/FluentAvalonia/AvaloniaEdit or WinUI packages; `PresentationAssemblyReferenceTests` enforces
this. Shared logic goes in Presentation/Core, never duplicated into both front ends.

## Commands

- `Paarde.slnx`: cross-platform solution (no WinUI). `Paarde.Windows.slnx`: everything plus WinUI.
- Build: `dotnet build Paarde.Windows.slnx -v q -nologo -clp:ErrorsOnly` (use `Paarde.slnx` if the
  change doesn't touch WinUI).
- Test: the tests use VSTest, not Microsoft Testing Platform. Use
  `dotnet test <Project> --verbosity minimal --nologo` with `--filter "FullyQualifiedName~Name"` for
  the tests you touched. Do **not** use `--output`: under VSTest it sets the build output directory.
- `Paarde.WinUI.UiTests` launches the real app and needs an unlocked interactive desktop. Run it only
  when asked or when WinUI UI changed.
- `Paarde.Core.Tests` has known environment-dependent failures (baseline in
  `specs/winui-frontend/tasks.md` T0). Compare against the baseline, not against zero.
- The first WinUI build downloads monaco-editor from npm (SHA-512 checked) into `obj/`.

## Workflow

- Features are spec-driven: `specs/<feature>/requirements.md`, `design.md`, `tasks.md`. Reference task
  and requirement IDs (e.g. `T6.3.2`, `R2.3`) in code comments that explain a non-obvious choice, and tick
  tasks off with a dated "Done" note.
- Bar for every task: both solutions build with **0 warnings**; test pass counts don't drop.
- `ROADMAP.md` tracks epics; older notes use the pre-rename `CodeGenToTutorial.*` names on purpose.
  Don't rewrite them.
- Public repo (github.com/kevinRForshey/Paarde): only this project's own work goes in commits.
- Both apps share settings in `%AppData%/Paarde/ApplicationData`.
