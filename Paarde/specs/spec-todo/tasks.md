# Implementation tasks — Spec ToDo page

Each task references the requirement(s) it satisfies. This file is itself a spec the new page
can open.

## Epic: Spec engine (`Paarde.Core`)

- [x] T1 Model types in `Paarde.Core/SpecTodo/`: `SpecItemKind` (+ display / plural / prefix
  info), `SpecItemStyle` records, `SpecNode` / `TextLine` / `SpecItem` / `SpecDocument`,
  `SpecItemStatus`, `SpecItem.Key`. _(NFR-1, R3.8)_
- [x] T2 `SpecParser`: headings with levels, kind prefixes and own checkbox; task-list lines with
  indentation nesting; opaque-text ownership; fenced code blocks; line endings and trailing
  newline. Backtracking-safe regexes with a match timeout. _(SF-1..SF-12, NFR-3)_
- [x] T3 `SpecSerializer`: re-render only modified lines, `RenderLine`. _(R6.2, NFR-2)_
- [x] T4 `SpecEditor`: set-checked with propagation and the plain-heading checkbox rule; rename;
  set kind; add sibling / child; delete; move; indent / outdent; `Can*` queries. _(R4, R5)_
- [x] T5 Port `SpecEngineTest.kt` to `Paarde.Core.Tests/SpecTodo/SpecEngineTests.cs`; add the
  repo-wide Markdown round-trip test and the long-line performance test. _(NFR-2, NFR-3, AC-1..AC-5)_

## Epic: File services (`Paarde.Core`)

- [x] T6 `ISpecFileService` / `SpecFileService`: encoding-aware read, conflict-checked atomic
  write, `SpecFileConflictException`. Tests for BOM / UTF-16 / CRLF, conflict, read-only, no
  leftover temp file. _(R6.3, R6.7, R7.3, SF-12)_
- [x] T7 `SpecFileDiscovery.Discover`: fixed root names, `specs/**`, `.kiro/specs/**`,
  gitignore-aware, capped, ordered. Tests with `TempDirectory`. _(R2.1)_
- [x] T8 `ISpecFileWatcher` / `SpecFileWatcher`: change / delete / rename, atomic-replace
  pattern reported as change. Tests. _(R7.1, R7.5)_

## Epic: Presentation

- [x] T9 `FilePickerRequest` / `FileTypeFilter` and the `IFilePickerService.PickFilesAsync(request)`
  overload; update `FakeFilePickerService`. _(R2.2)_
  - Done. Avalonia uses `StorageProvider` patterns plus an All files fallback; WinUI uses `Microsoft.Windows.Storage.Pickers.FileOpenPicker`.
- [x] T10 `ExplorerViewModel.OnNavigatedTo` `LspLocation` branch, with tests. _(R3.9, R2.5)_
  - Done. Opens the file and queues the caret target; a missing file opens nothing.
- [x] T11 `SpecTodoSettingsKeys`, `SpecTodoWorkspaceState`, enums `SpecTodoFilter` /
  `SpecTodoViewMode`. _(R2.3, R3.8, R6.4)_
  - Done. Collapsed keys are stored as `<specPath>|<itemKey>` so they survive switching specs.
- [x] T12 `SpecTodoItemViewModel` and the row builder: hierarchy, by-kind groups, filter, search,
  counters, three-state status, collapsed keys. _(R3.1..R3.8)_
  - Done.
- [x] T13 `SpecTodoViewModel` loading: working-directory tracking, discovery, picker, browse,
  restore per working directory, empty state, open in Explorer. _(R2, R1.3)_
  - Done. Deviation from R1.3: the shell's `IConfirmNavigationAway` dialog only offers Leave without saving / Stay, so there is no Save button there; leaving discards pending changes (Ctrl+S or auto-save first). Switching working directory with unsaved changes does ask Save / Discard.
- [x] T14 `SpecTodoViewModel` checking and editing commands, `SpecTodoItemEditorViewModel`
  inline editor, `CanExecute` wiring. _(R4, R5)_
  - Done.
- [x] T15 `SpecTodoViewModel` save / revert / auto-save / Undo Save, conflict flow, watcher
  handling with debounce, deleted / renamed spec. _(R6, R7)_
  - Done. External-change debounce 300 ms; collapsed-state settings writes debounced 500 ms.
- [x] T16 DI registration (`AddPaardePresentation`), command-palette entries. _(R1.2)_
  - Done. Palette: Go to Spec ToDo, Spec ToDo: Save, Spec ToDo: Reload.
- [x] T17 `SpecTodoViewModelTests` (+ `FakeSpecFileService`, `FakeSpecFileWatcher`). _(NFR-5)_
  - Done. 42 tests.

## Epic: Front ends

- [x] T18 Avalonia: `SpecTodoView.axaml` (picker, progress, command bar, InfoBar, TreeView,
  inline editor, context menu, key bindings), `FilePickerService` overload, `PageService`, nav
  item, DI. _(R1.1, R3, R4, R5, NFR-6)_
  - Done. Builds; app starts. The `FilePickerService` overload landed in T9; DI is the transient view registration.
- [x] T19 WinUI: `SpecTodoView.xaml` mirroring T18 with `KeyboardAccelerator`s and
  `MenuFlyout`, `FilePickerService` overload, `PageService`, nav item, DI. _(R1.1, R3, R4, R5,
  NFR-6)_
  - Done (not built here - written on Linux). Done rows are dimmed but not struck through, since WinUI's `MarkdownTextBlock` has no `TextDecorations`. Toolbars use the toolkit `WrapPanel`.
- [ ] T20 WinUI UI tests: page in both modes in `PageChecks`; check-and-save flow. _(AC-7)_
  - Partly done. "Spec ToDo" added to the Editor-focused page smoke test. Still to do: Flow/Wizard mode, where the page isn't in the nav, and a check-and-save flow test.

## Epic: Docs and verification

- [x] T21 README "What it does" entry and `ROADMAP.md` Epic 32 status update.
  - Done.
- [ ] T22 Manual verification in both front ends against this repo's `ROADMAP.md` and
  `specs/*/tasks.md`: check off, every edit operation, save, `git diff` shows only intended
  lines; external edit in Explorer reloads the page; conflict flow. _(AC-2..AC-6)_
