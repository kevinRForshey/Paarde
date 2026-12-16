# Implementation tasks — Specs page, working list, and nav icons

Each task references the requirement(s) it satisfies. Phases are ordered so each one ships on its
own: icons and renames first (small, visible), then the working list, then the Specs page, then
create / edit.

## Epic: Nav icons and renames

- [x] T1 Add `tools/icons/subset-material-symbols.sh` (pinned upstream commit, instancer +
  `pyftsubset`, `nav-icons.txt`), generate `MaterialSymbolsOutlined-Subset.ttf`, check in the
  font, the `.codepoints` file and the license notice. _(R2.1, NFR-3)_
  - Done. Subset is 3.7 KB (18 glyphs); license notice in README.md and next to the font.
- [x] T2 `Paarde.Presentation/Icons/NavIcons.cs`; `NavIconsTests` checks names ↔ codepoints
  against `.codepoints` and that values are distinct. _(R2.2, R2.4)_
  - Done. Codepoints verified against the pinned upstream file (home E9B2, history E8B3).
- [x] T3 Avalonia: link the font as `AvaloniaResource`, `MaterialSymbolsFont` + `NavIconFontSize`
  resources, `FontIconSource` on every nav item, Flow/Wizard items in `ShellView.axaml.cs`
  (Home at the top, Compose and Review after ToDo), the Settings item icon. Glyph-presence test
  in Avalonia.Tests. _(R1.1, R1.2a, R2.1–R2.3)_
  - Done. `Helpers/NavIconSources.cs` builds code-side icons; Settings icon set on
    `TemplateApplied`. `NavIconSourcesTests` reads the embedded font's cmap. Specs slot waits for T13.
- [x] T4 WinUI: link the font as `Content`, `NavIconResources.xaml`, `FontIcon` on every nav item,
  Flow/Wizard items in `ShellView.xaml.cs` (same placement as T3), Settings item icon.
  _(R1.1, R1.2a, R2.1–R2.3)_
  - Done, not built (WinUI needs Windows). `Styles/NavIconResources.xaml` + `Helpers/NavIconFactory.cs`;
    Settings icon set on `Loaded`. `NavIconResourcesTests` (Presentation.Tests) guards the glyph copy.
- [x] T5 Rename Spec ToDo → ToDo in user-visible text: nav items, `PageTitle`, resource strings,
  palette entries, README, WinUI UI-test names (`PageChecks`, T20/T30/T33 tests). No class,
  file or settings-key renames. _(R1.3)_
  - Done. Palette entries are "Go to ToDo", "ToDo: Save", "ToDo: Reload". Log messages and code
    comments keep "Spec ToDo".
- [ ] T6 Manual check: both front ends, light / dark / high contrast, pane collapsed and expanded,
  both interface modes. Tune `NavIconFontSize`. _(AC-1, R2.3)_

## Epic: Working list (`Paarde.Core` + `Paarde.Presentation`)

- [x] T7 `SpecProgressCalculator` in Core; move the ToDo header's done / total counting into it
  and use it from `SpecTodoViewModel`. Tests against this repo's `specs/*/tasks.md`. _(R3.5)_
  - Done. `SpecProgress` (Done / Total / Percent / IsComplete); `SpecDocument.Progress()` delegates
    to the calculator. `SpecProgressCalculatorTests` covers every `specs/*/tasks.md`.
- [ ] T8 `ISpecWorkingSet` / `SpecWorkingSet`, `SpecWorkingSetEntryViewModel`, and the in-memory
  per-directory `SpecWorkingSetState` (session-only, nothing saved),
  plus `SpecProgressRefresher` (watchers, cache, debounce, dispatcher). `SpecWorkingSetTests`.
  _(R3, NFR-2)_
- [ ] T9 Pure move: extract `SpecFileTreeViewModel` (tree, filter, counter, folder choice) out of
  `SpecTodoViewModel`, with its tests; `SpecsWorkspaceState` with migration of `SpecFolder` /
  `ShowSpecFiles`. No behaviour change. _(R4.2)_
- [ ] T10 `IDialogService.ChooseAsync` (+ Avalonia / WinUI `ContentDialog` implementations,
  fake); `IActiveSpecGuard` implemented by `SpecTodoViewModel`. _(R7.2)_
- [ ] T11 `SpecTodoViewModel`: follow `ActiveChanged`, stop restoring `SpecPath` at startup
  (R3.7), switcher
  (`WorkingSetEntries`, `SelectedWorkingSetEntry` with revert on cancel), empty state, remove the
  file tree / Choose Folder / Browse, `Saved` event, `PendingChangesPath`. Update tests.
  _(R7.1–R7.5)_

## Epic: Specs page

- [ ] T12 `SpecsViewModel`: working-list commands (add / add folder with >10 confirm / add from
  file / remove / move / clear / activate / open in ToDo / locate missing), owns
  `SpecFileTreeViewModel` with `IsInWorkingSet` markers, empty states, totals footer. Tests.
  _(R3.3–R3.8, R4)_
- [ ] T13 DI registration, `PageService.Configure<SpecsViewModel, SpecsView>()` in both front
  ends, Specs nav item between Explorer and ToDo (R1.1 / R1.2 order), palette entries **Go to Specs** /
  **Specs: Add Spec to Working List…**. _(R1.1, R1.2, R1.4)_
- [ ] T14 Avalonia `SpecsView` (working list with drag reorder and progress, shared
  `SpecFileTreeControl` extracted from `SpecTodoView`, splitters, pane toggles); ToDo view:
  switcher, empty state, file tree removed. _(R4, R7.3, R7.4, NFR-4, NFR-5)_
- [ ] T15 WinUI `SpecsView` and ToDo view changes mirroring T14. _(R4, R7.3, R7.4, NFR-4, NFR-5)_

## Epic: Create and edit specs

- [ ] T16 `SpecSlug`, `SpecTemplates` + embedded templates, `ISpecFileService.WriteNewAsync`,
  `.editorconfig` end-of-line lookup. Tests (render, no leftover placeholders, parse and
  round-trip). _(R5.2, R5.3, R5.5)_
- [ ] T17 `NewSpecPanelViewModel` and the New Spec flow (add all, activate `tasks.md`, open in
  editor); palette **Specs: New Spec…**; ToDo empty-state **New Spec…** via navigation
  parameter. Tests. _(R5, R7.4)_
- [ ] T18 `SpecEditorPaneViewModel`: load / save / revert, conflict and external-change
  `InfoBar`s, read-only while ToDo has pending changes to the same file, preview blocks,
  navigation-away guard. Tests. _(R6)_
- [ ] T19 Avalonia: New Spec panel and Editor pane (`CodeEditor` markdown + `MarkdownDocumentView`
  preview). _(R5.1, R6.1, R6.2)_
- [ ] T20 WinUI: New Spec panel and Editor pane (lazy Monaco instance). _(R5.1, R6.1, R6.2)_

## Epic: Docs and verification

- [ ] T21 WinUI UI tests: Specs and ToDo in both modes' smoke tests;
  `Specs_SelectingAnEntryLoadsItInToDo`; `Specs_NewSpecCreatesFilesAndActivatesTasks`; move the
  Epic 32 file-tree UI test to the Specs page. _(AC-8, NFR-4)_
- [ ] T22 README, `ROADMAP.md` Epic 33 status, and a note in `specs/spec-todo/requirements.md`
  that R2.2 / R8 moved to this spec. _(R1.3)_
- [ ] T23 Manual verification in Avalonia against this repo: AC-2 to AC-7. _(AC-2..AC-7)_
- [ ] T24 Verify on Windows: `Paarde.Windows.slnx` builds, T21 tests pass, AC-1 icons. _(AC-1, AC-8)_
