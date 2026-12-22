# Architecture

A one-page map of how Paarde is put together. Decisions and their reasons are in
[`docs/adr/`](docs/adr/); feature specs are in [`specs/`](specs/).

## Layers

```
 Paarde.Avalonia ──▶ Paarde.Presentation ──▶ Paarde.Core
 (Linux, macOS, Windows)
```

| Project | Holds | May reference |
|---|---|---|
| `Paarde.Core` | Domain and I/O: spec parsing and `spec.json` ([ADR 4](docs/adr/0004-spec-json-content-hashes.md)), the Claude Code CLI runner (`ILlmRunner`), file apply/backup, git, build/test runner, language servers, terminal PTY. | Nothing in the solution |
| `Paarde.Presentation` | View models, the flow coordinator, settings/navigation/dialog contracts, strings. No UI framework ([ADR 2](docs/adr/0002-ui-free-presentation.md)). | Core |
| `Paarde.Avalonia` | Views (AXAML), platform services (pickers, dialogs, `IUiDispatcher`), DI host ([ADR 1](docs/adr/0001-avalonia-primary-ui.md)). | Presentation, Core |

Dependencies point one way. `PresentationAssemblyReferenceTests` fails the build if
Presentation picks up an Avalonia assembly. A WinUI 3 front end existed until it was retired
([ADR 8](docs/adr/0008-retire-winui-front-end.md)).

## Runtime shape

- **Composition:** the front end builds a `Microsoft.Extensions.Hosting` host in `App`. View
  models and Core services are singletons. `AddPaardePresentation()` registers the shared view
  models and services (settings, secure storage, the flow coordinator); the front end adds its
  implementations of the UI contracts (`INavigationService`, `IDialogService`, `IUiDispatcher`,
  `I*PickerService`, `IThemeSelectorService`).
- **Two agent sessions:** `AgentSessions` holds one session per work mode. Each session has a
  prompt, a review, a code review and a result store. The Spec session is the original set of
  singletons, which the Build step, Test step, trace and Verify still inject, so they can't see
  Code-mode results. `AgentSessionFactory` builds the Code session with its own result store, run
  history writer and an apply service whose applies aren't traced to a spec. Consumers that follow
  the mode (open file tabs' diff gutters, the Project tree's change dots, the Agent panel) use
  `IActivePromptResults` or `AgentSessions.Active`. Backups and apply history are shared, so Undo
  covers both modes.
- **One shell, five steps** ([ADR 5](docs/adr/0005-flow-is-the-only-shell.md)):
  `FlowCoordinator` owns the current step (Project → Spec → Build → Test → Save) and maps each
  to a page through flow page adapters (`FlowPageAdapters.cs`). Explorer, Terminal, History, Settings and the full task
  editor are *tools* pages behind the **Tools ▾** menu; the rail's "← Back to <step>" returns to
  the flow.
- **Two work modes, one shell** ([ADR 9](docs/adr/0009-two-work-modes.md)): `IWorkModeService`
  (`WorkModeService`) holds **Spec** or **Code**, remembered per project folder, and switched by
  the toolbar's **Spec | Code** switch or `Ctrl+Shift+M`. Only the shell-level view models react to
  it. In Code mode the toolbar shows the file breadcrumb instead of the stepper, the layout loads
  its Code profile (`Layout.Shell.Code.*`), the step tab is hidden but kept alive, the Flow tool
  window leaves the strips, and `CodeStartViewModel` fills an empty centre. Pages never branch on
  the mode. Two bridges cross between the modes: **Turn into a spec** (`ChatSpecSeed` fills the
  Spec step's describe card) and **Edit code by hand** (`ManualTaskService`: a working-tree
  snapshot at start, then review, tick and trace at Mark done).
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

### Closing the loop (`specs/spec-closed-loop`)

The loop from requirements to verified code. The pure parts are in `Paarde.Core/Specs`; the view
models are in `Paarde.Presentation/ViewModels/Flow`.

- **Check.** `SpecLint` runs a phase's rules over a document and its `RequirementIndex`, and honours
  `<!-- paarde-ignore: … -->` comments. `SpecLintViewModel` re-checks while the user types and puts
  the findings in the phase's Check panel. Approving a document with errors asks first.
- **Trace.** `TraceStore` (Core) appends to the spec's `trace.json` for each apply made for spec
  tasks, and takes entries out again on Undo and Revert all. `IdMentionIndex` scans the project for
  requirement IDs, and test names like `R1_2_…` in test projects. `SpecTrace` joins requirements,
  tasks, trace entries and mentions into rows, and `TraceViewModel` shows them on the Trace tab.
- **Change impact.** Approving requirements records each requirement's hash and text in `spec.json`.
  On the next approval, `RequirementDiff` compares them and finds the done tasks that cover what
  changed. `ChangeImpactViewModel` (the Impact dialog) reopens the tasks the user ticks.
- **Verify & close.** `VerificationPlan` gives each leaf requirement and `AC-` item its evidence: the
  last check run with a test mention, the agent's verdict (`VerifyPrompt` and `IVerifyAgent`, which
  records its own run and leaves the Build session alone), or the user's sign-off in `spec.json`.
  `SpecCloseService` writes `verification.md` and closes the spec in `spec.json`. From then on
  `SpecGate` reports `Done`, or `Reopened` once the requirements hash changes. `VerifySpecViewModel`
  drives the Verify card on the Test step.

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
| `Paarde.Avalonia.RenderTests` | Starts the real app headless, walks every flow page and Code mode, fails on binding errors |

CI (`.github/workflows/ci.yml`) runs them all on Linux and Windows and enforces a 90%
line-coverage floor on Core and Presentation.

## Where to start reading

- `Paarde.Presentation/Services/FlowCoordinator.cs`: the five steps and how pages attach.
- `Paarde.Presentation/ViewModels/SpecStepViewModel.cs`: the Spec step and its phases.
- `Paarde.Presentation/Services/WorkModeService.cs` and `AgentSessions.cs`: the work mode and
  the two agent sessions.
- `Paarde.Core/Specs/`: discovery, parsing, traceability, `spec.json`.
- `Paarde.Avalonia/App.axaml.cs`: every registration in one place.
