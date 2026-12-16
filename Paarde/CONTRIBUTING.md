# Contributing

## Setup

```bash
./scripts/install-hooks.sh    # from the repo root, once per clone
```

This turns on the repo's commit-msg hook and commit template. Undo with
`git config --unset core.hooksPath && git config --unset commit.template`.

## Commit messages

```
Epic 36 phase G: render smoke tests, docs and coverage        ← subject, ≤ 72 chars

Headless render test walks every flow page and fails on        ← body, wrapped at 72
binding errors. Docs lead with the SDD workflow.

- T31 Headless render smoke test (Paarde.Avalonia.RenderTests)  ← task checklist
- T32 Coverage floors still pass: Core 92.5%, Presentation 92.5%
- T34 Older flow specs annotated; RepoSpecsLoadTests guards them
```

- **Subject:** one line, imperative, at most 72 characters. It's what `git log --oneline`, GitHub
  and the release changelog show (`scripts/release.sh` builds the changelog from subjects).
- **Blank line, then the body:** what changed and why. Put the list of finished spec tasks
  here, not in the subject.
- `git commit` with no `-m` opens the template in your editor. With `-m`, pass it twice
  (`-m "subject" -m "body"`) so git adds the blank line.

The hook rejects a subject over 72 characters or a missing blank line. If aspell or hunspell has
an English dictionary installed (`aspell-en` or `hunspell-en_us`), it also flags misspelled
words. Words in backticks, CamelCase, IDs like `T31` or `R1.2`, and paths are skipped. Add real
words it doesn't know to `.commit-words` at the repo root. To skip the hook once, use
`git commit --no-verify`.

History isn't rewritten to fix old messages.

## Specs first

New features start as a spec in `specs/<name>/` (requirements, design, tasks), usually written in
Paarde itself. Each task names the requirements it covers. When a task is done, tick it and add a
dated note saying what was built, especially if it was built differently from the plan.

## Code

- Layering and the reasons for it: [ARCHITECTURE.md](ARCHITECTURE.md) and [docs/adr/](docs/adr/).
  Presentation must not reference a UI framework; a test enforces it.
- Error handling follows [ADR 6](docs/adr/0006-error-handling-policy.md): filtered catches that
  log and show a status, `async void` only on guarded event handlers.
- Warnings fail the build in every project. WinUI only builds on Windows, so the Windows CI job
  is what catches its warnings.
- A view model stays under 800 lines, and `ViewModelSizeTests` fails the build when one goes over.
  Move row, tree, persistence or command-running logic into a helper class that's tested on its
  own (see `ViewModels/SpecTodo/`, `ViewModels/Prompt/` and `ViewModels/Tutorial/`).
- A view's code-behind gets its view model from `App.GetService`, plus UI plumbing only (a logger,
  `ILocalSettingsService` for pane widths, `IActiveEditorContext`). Runners, stores and file
  services are reached through the view model. `ViewServiceLookupTests` enforces this.
- `ErrorHandlingPolicyTests` checks ADR 6 across every front end: each `async void` wraps its
  whole body in `try`, and each broad catch has a comment saying why it's broad.

## Tests

```bash
dotnet build Paarde.slnx
dotnet test Paarde.Core.Tests/Paarde.Core.Tests.csproj
dotnet test Paarde.Presentation.Tests/Paarde.Presentation.Tests.csproj
dotnet test Paarde.Avalonia.Tests/Paarde.Avalonia.Tests.csproj
dotnet test Paarde.Avalonia.RenderTests/Paarde.Avalonia.RenderTests.csproj
```

Run one test project per command (the render tests need their own process). CI fails if line
coverage of `Paarde.Core` or `Paarde.Presentation` drops below 90%.

## Screenshots

`docs/images/` holds the README screenshots and `flow.gif`. They're rendered headless from a
demo project (Avalonia.Headless + Skia, the same setup as `Paarde.Avalonia.RenderTests`) so
they don't depend on a desktop or a theme. Re-render them when a flow page changes visibly.
