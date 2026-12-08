# Architecture

A one-page map of how Paarde is put together. Decisions and their reasons are in
[`docs/adr/`](docs/adr/); feature specs are in [`specs/`](specs/).

## Layers

```
 Paarde.Avalonia ──┐                      (Linux, macOS, Windows)
                   ├──▶ Paarde.Presentation ──▶ Paarde.Core
 Paarde.WinUI ─────┘    (preview, Windows only)
```

| Project | Holds | May reference |
|---|---|---|
| `Paarde.Core` | Domain and I/O: spec parsing and `spec.json` ([ADR 4](docs/adr/0004-spec-json-content-hashes.md)), the Claude Code CLI runner (`ILlmRunner`), file apply/backup, git, build/test runner, language servers, terminal PTY. | Nothing in the solution |
| `Paarde.Presentation` | View models, the flow coordinator, settings/navigation/dialog contracts, strings. No UI framework ([ADR 2](docs/adr/0002-ui-free-presentation.md)). | Core |
| `Paarde.Avalonia` | Views (AXAML), platform services (pickers, dialogs, `IUiDispatcher`), DI host ([ADR 1](docs/adr/0001-avalonia-primary-ui.md)). | Presentation, Core |
| `Paarde.WinUI` | The same pages in WinUI 3; a preview ([ADR 3](docs/adr/0003-two-front-ends-winui-preview.md)). Builds only in `Paarde.Windows.slnx`. | Presentation |

Dependencies point one way. `PresentationAssemblyReferenceTests` fails the build if
Presentation picks up an Avalonia assembly.

## Runtime shape

- **Composition:** each front end builds a `Microsoft.Extensions.Hosting` host in `App`. View
  models and Core services are singletons. `AddPaardePresentation()` registers the shared view
  models and services (settings, secure storage, the flow coordinator); the front end adds its
  implementations of the UI contracts (`INavigationService`, `IDialogService`, `IUiDispatcher`,
  `I*PickerService`, `IThemeSelectorService`).
- **One shell, five steps** ([ADR 5](docs/adr/0005-flow-is-the-only-shell.md)):
  `FlowCoordinator` owns the current step (Project → Spec → Build → Test → Save) and maps each
  to a page through flow page adapters (`FlowPageAdapters.cs`). Explorer, Terminal, History, Settings and the full task
  editor are *tools* pages behind the **Tools ▾** menu; the rail's "← Back to <step>" returns to
  the flow.
- **Navigation** is by view-model type name (`INavigationService.NavigateTo(typeof(X).FullName)`),
  so Presentation never sees a view type. Pages that care implement `INavigationAware` and
  `IConfirmNavigationAway`.
- **Threading:** Core work runs off the UI thread; results come back through
  `IUiDispatcher.Post` and debounced work uses `IUiTimer`. Tests use synchronous fakes.

## The spec-driven loop

1. **Spec step** (`SpecStepViewModel` + `SpecWorkspaceViewModel`): discovers `specs/<name>/` and
   `.kiro/specs/<name>/` folders, shows the Requirements / Design / Tasks phases, drafts a phase
   through `SpecDraftRunner` (Claude Code, with the approved phases as context), and records
   approvals in `spec.json` with a content hash per phase.
2. **Build step**: only approved, open tasks are sent. The prompt carries the requirements and
   design; the result comes back as a tutorial of proposed file changes that the user reviews,
   edits and applies (`ApplyOrchestrationService`, with backups and an apply history).
3. **Test step**: runs the configured build/test commands, then offers the tasks the agent says it
   finished for the user to confirm and tick off in `tasks.md`.
4. **Save step**: stages and commits with a message drafted from the spec; push is optional.

Specs are plain Markdown on disk. Paarde re-reads them when they change outside the app
(`SpecFolderWatcher`), and never overwrites an external edit without asking.

## Errors and logging

Expected failures (I/O, permissions, bad JSON, a missing CLI) are caught with exception
filters where they happen, logged through `ILogger`, and shown on the page as an InfoBar status.
Unexpected exceptions are not swallowed. `async void` only appears on UI event handlers and
always has its own try/catch. Warnings fail the build. The full policy is
[ADR 6](docs/adr/0006-error-handling-policy.md).

## Tests

| Project | Covers |
|---|---|
| `Paarde.Core.Tests` | Parsers, spec status, runners (with fake processes), apply/backup, git |
| `Paarde.Presentation.Tests` | View models and the flow coordinator, against fakes of every contract |
| `Paarde.Avalonia.Tests` | Custom controls (code editor, terminal, Markdown view) and converters |
| `Paarde.Avalonia.RenderTests` | Starts the real app headless, walks every flow page, fails on binding errors |
| `Paarde.WinUI.UiTests` | FlaUI smoke tests (Windows desktop only) |

CI (`.github/workflows/ci.yml`) runs all but the last on Linux and Windows and enforces a 90%
line-coverage floor on Core and Presentation.

## Where to start reading

- `Paarde.Presentation/Services/FlowCoordinator.cs`: the five steps and how pages attach.
- `Paarde.Presentation/ViewModels/SpecStepViewModel.cs`: the Spec step and its phases.
- `Paarde.Core/Specs/`: discovery, parsing, traceability, `spec.json`.
- `Paarde.Avalonia/App.axaml.cs`: every registration in one place.
