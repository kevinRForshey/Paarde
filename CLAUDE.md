# Paarde

Desktop app that wraps the Claude Code CLI: prompt → Claude response → step-by-step tutorial → user
reviews/edits/selectively applies file changes. Two front ends over shared view models.
All code lives in `Paarde/`; run every command below from there.

## Projects

```
Paarde.Core           domain: CLI runner, response parser, diff builder, apply service, stores
Paarde.Presentation   UI-agnostic view models (CommunityToolkit.Mvvm), DI via AddPaardePresentation()
Paarde.Avalonia       cross-platform front end (Avalonia 11 + FluentAvaloniaUI)
*.Tests               xunit v2 (VSTest runner)
```

Dependency rule: Core ← Presentation ← Avalonia. `Paarde.Presentation` must never reference
Avalonia/FluentAvalonia/AvaloniaEdit or any other UI packages; `PresentationAssemblyReferenceTests` enforces
this. Logic goes in Presentation/Core; Avalonia holds views and platform services only.
The WinUI front end was removed (`Paarde/docs/adr/0008`).

## Commands

- Build: `dotnet build Paarde.slnx -v q -nologo -clp:ErrorsOnly`.
- Test: the tests use VSTest, not Microsoft Testing Platform. Use
  `dotnet test <Project> --verbosity minimal --nologo` with `--filter "FullyQualifiedName~Name"` for
  the tests you touched. Do **not** use `--output`: under VSTest it sets the build output directory.
- `Paarde.Core.Tests` has known environment-dependent failures (baseline in
  `specs/winui-frontend/tasks.md` T0). Compare against the baseline, not against zero.

## Workflow

- Features are spec-driven: `specs/<feature>/requirements.md`, `design.md`, `tasks.md`. Reference task
  and requirement IDs (e.g. `T6.3.2`, `R2.3`) in code comments that explain a non-obvious choice, and tick
  tasks off with a dated "Done" note.
- Bar for every task: `Paarde.slnx` builds with **0 warnings**; test pass counts don't drop.
- `ROADMAP.md` tracks epics; older notes use the pre-rename `CodeGenToTutorial.*` names on purpose.
  Don't rewrite them.
- Public repo (github.com/kevinRForshey/Paarde): only this project's own work goes in commits.
- The app keeps its settings in `%AppData%/Paarde/ApplicationData`.
