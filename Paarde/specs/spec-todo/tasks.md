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
  - Written, not yet run (needs Windows). `AppSession` seeds a root `TODO.md` so the page opens a spec. "Spec ToDo" is in both modes' page smoke tests (the nav item is there in Flow/Wizard mode too, after Home/Compose/Review). `SpecTodo_CheckingAnItemAndSaving_RewritesOnlyThatLine` checks an item, confirms nothing is written before Save, saves, and compares the file byte for byte. Tick this once the tests pass on Windows.

## Epic: Docs and verification

- [x] T21 README "What it does" entry and `ROADMAP.md` Epic 32 status update.
  - Done.
- [ ] T22 Manual verification in both front ends against this repo's `ROADMAP.md` and
  `specs/*/tasks.md`: check off, every edit operation, save, `git diff` shows only intended
  lines; external edit in Explorer reloads the page; conflict flow. _(AC-2..AC-6)_

## Epic: Spec folder and document pane (R8, R9)

- [x] T23 `SpecFileDiscovery.DiscoverAll` + `IsMarkdownFile`: recursive, ranked, skips hidden /
  build / gitignored folders, capped. _(R8.2, R8.7)_
  - Done.
- [x] T24 `MarkdownBlock` model and `MarkdownBlockParser` (headings, paragraphs, nested and task
  lists, code, quotes, rules, tables, front matter, `IndexOfLine`); `MarkdownInlineParser.ParseSpans`
  made public. _(R9.2, R9.3)_
  - Done.
- [x] T25 `SpecTodoWorkspaceState` fields (`SpecFolder`, `ShowSpecFiles`, `ShowDocument`,
  `Do4cumentAsSource`) and resource strings. _(R8.1, R8.6, R9.2, R9.4)_
  - Done.
- [x] T26 `SpecFileNodeViewModel`; `SpecTodoViewModel` spec folder (`ChooseSpecFolder`,
  `UseWorkingDirectoryFolder`, `RefreshSpecFiles`), `SpecTree` with filter / count / selection
  sync, `DocumentText` / `DocumentBlocks` / `SelectedSourceLine`, pane toggles; takes
  `IFolderPickerService`. _(R8, R9)_
  - Done.
- [x] T27 Tests: `DiscoverAll`, `MarkdownBlockParserTests`, view-model tests for tree, filter,
  folder choice and document pane. _(NFR-1, NFR-5)_
  - Done. Core 635, Presentation 477 passing.
- [x] T28 Avalonia: `MarkdownDocumentView`, three-pane `SpecTodoView` (folder bar, file tree,
  splitters, document pane with Rendered / Source), pane column collapse. _(R8, R9, NFR-6)_
  - Done. Builds.
- [x] T29 WinUI: `MarkdownDocumentView` (with `MarkdownTextBlock.AppendSpans` refactor) and the same
  layout with `x:Bind` and toolkit `GridSplitter`; folder rows toggle on invoke. _(R8, R9, NFR-6)_
  - Written on Linux, not built. `ItemsTree` and `Save` UIA names unchanged for the T20 tests.
- [ ] T30 Verify on Windows: `Paarde.Windows.slnx` builds, T20 UI tests pass, and the new panes
  work (AC-8, AC-9). Add a UI smoke check that the Spec files and Spec document panes exist.
  - UI test written, not yet run: `SpecTodo_FileTreeOpensAnotherSpecAndTheDocumentPaneShowsIt`
    picks `notes.md` in the file tree, checks its checklist replaces TODO.md's, then switches
    back (the class shares one app). The XAML compiler can't run on Linux, so WinUI is unbuilt.
- [ ] T31 Manual verification in Avalonia against this repo: Choose Folder on `specs/`, filter,
  open files from the tree, toggle panes, Rendered / Source, highlight follows the selection,
  unsaved check shows in the document. _(AC-8, AC-9)_
  - `MarkdownDocumentViewTests` (Avalonia.Tests) cover block rendering and the highlight. The
    click-through itself still needs a person: no headless Avalonia or input tooling here.
- [x] T32 SF-13 plain list items as checklist items: `CheckboxStyle.HasBox`, `PlainList` in the
  parser (not under a boxed task, not rules), `WritesBox` in the serializer; engine tests for
  parsing, check / uncheck round trip and reload after checking a parent. _(SF-13, AC-10)_
  - Done. A speckit `plan.md` gives 42 items and still round-trips byte for byte.
- [ ] T33 WinUI: SF-13 needs no view changes (the engine is shared through `Paarde.Presentation`).
  UI test `SpecTodo_CheckingAPlainListStepAndSaving_WritesItsBoxes` seeds `docs/plan.md`, checks
  a plain step from the file tree, saves, and compares the file. _(SF-13, AC-10)_
  - Written, not yet run (needs Windows). Tick with T30.
