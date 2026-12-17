# Design — "Save tokens" toolbar checkbox

| Layer | Type | Job |
|---|---|---|
| Core | `IRtkService` / `RtkService` | Find, install and configure `rtk` through `IBuildTestRunner`; read the global hook. |
| Core | `IContextExclusionService` / `ContextExclusionService` | Pick deny rules per language; merge them into or remove them from `.claude/settings.local.json` (Newtonsoft `JObject`). |
| Presentation | `ITokenOptimizationService` / `TokenOptimizationService` | One `EnableAsync`/`DisableAsync` per `TokenOptimizer`. Reuses `IHeadroomService` and `IHeadroomProxyManager`. Returns a `TokenOptimizerOutcome` and never throws, except on cancellation. |
| Presentation | `TokenSaverViewModel`, `TokenOptimizerOptionViewModel` | The checkbox, the options, the summary. A `SemaphoreSlim` keeps operations in order (`UiTask.Run` per change). Listens to `IWorkingDirectoryContext.Changed` for R4.3. |
| Presentation | `MainToolbarViewModel.TokenSaver` | Exposes it to the Avalonia toolbar and calls `Start()` (load once). |
| Avalonia | `MainToolbar.axaml` | `CheckBox.toolbar` plus a chevron `Button` with a `Flyout`. |
| WinUI | `ShellView.xaml` | `CheckBox` plus a `DropDownButton` with a `Flyout`. `ShellView.TokenSaver` resolves the singleton and calls `Start()`. |

Notes

- `rtk init -g` was checked against rtk 1.3.0 with a temporary `HOME`. It runs without prompting
  with these flags, and `--uninstall` removes the hook, `RTK.md` and the `@RTK.md` line.
- `RtkService` looks in `~/.local/bin`, `~/.cargo/bin`, Homebrew's folders and WinGet's `Links` as
  well as PATH. A GUI launch often has a short PATH, and a fresh winget install isn't on this
  process's PATH. When an install succeeds but `rtk` still can't be found, the message asks the
  user to restart Paarde.
- `RtkService` reads `CLAUDE_CONFIG_DIR` if it's set. rtk itself writes under `HOME`, so with a
  custom config folder the hook check fails and that's reported, rather than claiming success.
