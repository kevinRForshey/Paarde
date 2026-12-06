# Design — Specs page, working list, and nav icons

Companion to `requirements.md` in this directory. Implements R1–R7.

## Summary

| Layer | New / changed pieces |
| --- | --- |
| `Paarde.Core` | `SpecProgress` + `SpecProgressCalculator` (parse and count, no I/O). `SpecTemplates` (embedded Markdown templates + `Render(name, date)`). `SpecSlug.From(name)`. |
| `Paarde.Presentation` | `ISpecWorkingSet` / `SpecWorkingSet` (shared state, persistence). `SpecWorkingSetEntryViewModel`. `SpecsViewModel` (page) with `NewSpecPanelViewModel` and `SpecEditorPaneViewModel`. `NavIcons` constants. Changes to `SpecTodoViewModel` (follow the active entry, drop the file tree), `CommandPaletteViewModel`, resource strings. |
| Front ends | Bundled `MaterialSymbolsOutlined-Subset.ttf`, `MaterialIcon` resources, `ShellView` nav items + Flow/Wizard code-behind, `SpecsView`, ToDo view changes, `PageService` registration, WinUI UI tests. |

Dependency rule unchanged: front end → `Paarde.Presentation` → `Paarde.Core`.

## Nav icons

### Font

- Source: `MaterialSymbolsOutlined[FILL,GRAD,opsz,wght].ttf` and its `.codepoints` file from
  `google/material-design-icons` (`variablefont/`), Apache-2.0. The license text ships next to
  the font (`Assets/Fonts/MaterialSymbols-LICENSE.txt`) and the notice is in `README.md` (the
  repo has no `THIRD-PARTY-NOTICES.md`).
- Subset with fonttools to keep it small (NFR-3), pinning the default axes (FILL 0, wght 400,
  GRAD 0, opsz 20) so both renderers see a static font:

  ```
  fonttools varLib.instancer MaterialSymbolsOutlined[...].ttf FILL=0 wght=400 GRAD=0 opsz=20 -o ms-static.ttf
  pyftsubset ms-static.ttf --unicodes-file=nav-icons.txt --output-file=MaterialSymbolsOutlined-Subset.ttf
  ```

  `nav-icons.txt` lists the R2.2 glyphs plus a small reserve (`construction` for Epic 34's Implement tab, `folder`, `add`, `edit`,
  `delete`, `save`, `play_arrow`, `stop`, `search`) so later in-page work doesn't need a re-subset.
  The script lives in `tools/icons/subset-material-symbols.sh` with the pinned upstream commit.
- Shipped once in `Paarde.Presentation/Assets/Fonts/` is not possible (each front end loads fonts
  from its own assets), so the file is linked into both projects:
  - Avalonia: `<AvaloniaResource Include="..\Paarde.Presentation\Assets\Fonts\*.ttf" Link="Assets\Fonts\%(Filename)%(Extension)" />`,
    family `avares://Paarde.Avalonia/Assets/Fonts#Material Symbols Outlined`.
  - WinUI: `<Content Include="...\*.ttf" Link="Assets\Fonts\..." CopyToOutputDirectory="PreserveNewest" />`,
    family `ms-appx:///Assets/Fonts/MaterialSymbolsOutlined-Subset.ttf#Material Symbols Outlined`.

### Glyph table

`Paarde.Presentation/Icons/NavIcons.cs` — names as constants, codepoints as strings:

```csharp
public static class NavIcons
{
    public const string Home      = "\uE9B2"; // home
    public const string Compose   = "\uE745"; // edit_note
    public const string Review    = "\uE560"; // rate_review
    public const string Explorer  = "\uE2C8"; // folder_open
    public const string Specs     = "\uE873"; // description
    public const string ToDo      = "\uE6B1"; // checklist
    public const string Terminal  = "\uEB8E"; // terminal
    public const string History   = "\uE8B3"; // history
    public const string Settings  = "\uE8B8"; // settings
}
```

`NavIconsTests` (Presentation.Tests) parses the checked-in `.codepoints` file and asserts each
constant's ligature name maps to its codepoint, and that the values are distinct (R2.4).
`NavIconSourcesTests` (Avalonia.Tests) opens the embedded font through `avares://` and asserts
each glyph is in its `cmap` table. `NavIconResourcesTests` (Presentation.Tests) asserts WinUI's
`NavIconResources.xaml` repeats the same glyphs, since WinUI can't be built on every OS.

### XAML

Both front ends expose `x:Static` access to `NavIcons` and a shared font resource:

- Avalonia (`App.axaml`): `<FontFamily x:Key="MaterialSymbolsFont">avares://…#Material Symbols Outlined</FontFamily>`.
  Nav items use `<ui:FontIconSource Glyph="{x:Static icons:NavIcons.Explorer}" FontFamily="{StaticResource MaterialSymbolsFont}" FontSize="20" />`.
  FluentAvalonia's `FontIconSource` renders inside the same `IconSourceElement` as
  `SymbolIconSource`, so alignment and the selection pill are unchanged.
- WinUI: `Styles/NavIconResources.xaml` (merged in `App.xaml`) holds `MaterialSymbolsFont`,
  `NavIconFontSize` and `<x:String x:Key="NavIcon.Explorer">&#xE2C8;</x:String>` entries, since
  WinUI lacks `x:Static`. Nav items use
  `<FontIcon Glyph="{StaticResource NavIcon.Explorer}" FontFamily="{StaticResource MaterialSymbolsFont}" FontSize="{StaticResource NavIconFontSize}" />`.
- Flow/Wizard items and the Settings item are built in code through `NavIconSources.Create`
  (Avalonia, `FontIconSource`) / `NavIconFactory.Create` (WinUI, `FontIcon`), which read the same
  two resources.
- Order (R1): `InsertFlowWizardMenuItemsIfNeededAsync` no longer inserts all three at index 0.
  It inserts Home at 0, then Compose and Review right after the ToDo item, found by its
  `NavigateTo` key rather than by a fixed index, so later nav changes don't move them. XAML order
  is Explorer, Specs, ToDo, Terminal, History.
- Settings: `NavigationView.SettingsItem` is cast to `NavigationViewItem` and its icon replaced:
  on `TemplateApplied` in Avalonia (FluentAvalonia builds it in the template), on `Loaded` in WinUI.
- Size: Material Symbols at opsz 20 sit visually larger than Segoe Fluent at the same em size;
  start at `FontSize="20"` and tune by eye to match the 16 px Fluent icon footprint (R2.3). The
  value lives in one resource (`NavIconFontSize`).

## Working list

### Model — `ISpecWorkingSet` (Presentation, singleton)

```csharp
public interface ISpecWorkingSet
{
    ReadOnlyObservableCollection<SpecWorkingSetEntryViewModel> Entries { get; }
    SpecWorkingSetEntryViewModel? Active { get; }
    event EventHandler<ActiveSpecChangedEventArgs>? ActiveChanged;   // old path, new path

    Task<SpecWorkingSetEntryViewModel> AddAsync(string path, bool makeActive = false);
    Task AddRangeAsync(IEnumerable<string> paths);
    void Remove(SpecWorkingSetEntryViewModel entry);
    void Move(SpecWorkingSetEntryViewModel entry, int newIndex);
    void Clear();
    Task<bool> SetActiveAsync(SpecWorkingSetEntryViewModel entry);  // false if the guard cancels
    void Relocate(SpecWorkingSetEntryViewModel entry, string newPath);
}
```

- **Memory only (R3.1).** There are no settings keys. The service keeps a
  `Dictionary<string, SpecWorkingSetState>` keyed by the normalised working directory, where
  `SpecWorkingSetState` is `{ List<string> Paths; string? ActivePath; }`. Every launch starts
  with an empty dictionary.
- Follows `IWorkingDirectoryContext.Changed`: stores the outgoing directory's list in the
  dictionary and loads the incoming directory's list, which is empty the first time.
- Removing the active entry activates the next one (or previous; none if empty).

### Active-spec guard

`SetActiveAsync` must let ToDo save or cancel first (R7.2). To keep `SpecWorkingSet` free of a
dependency on a page view model:

```csharp
public interface IActiveSpecGuard
{
    // Returns false to cancel the switch. Saves or discards ToDo's pending changes otherwise.
    Task<bool> ReleaseAsync(string currentPath);
}
```

`SpecTodoViewModel` implements it (auto-save on → save; else `IDialogService` three-way
Save / Discard / Cancel — this needs a new `IDialogService.ChooseAsync(title, message, options)`
returning the chosen index, with Avalonia `ContentDialog` and WinUI `ContentDialog`
implementations and a fake). DI registers `IActiveSpecGuard` → the `SpecTodoViewModel`
singleton.

### Progress

- `Paarde.Core/SpecTodo/SpecProgressCalculator.cs`: `SpecProgress Calculate(string text)` →
  `(int Done, int Total)`, using `SpecParser` and the same leaf counting the ToDo header uses
  (extract that counting from `SpecTodoViewModel` into Core so both share it).
- `SpecWorkingSetEntryViewModel` holds `Path`, `DisplayName`, `RelativePath`, `Done`, `Total`,
  `Percent`, `IsMissing`, `IsActive`, `IsLoading`.
- A `SpecProgressRefresher` (Presentation) reads files via `ISpecFileService`, calculates on a
  background task, caches by `(length, lastWriteUtc)`, debounced 300 ms, and marshals results via
  `IUiDispatcher` (NFR-2).
- Watching: one `ISpecFileWatcher` per entry (the watcher is per file today). If that proves
  heavy, extend `ISpecFileWatcher` with a multi-path mode; not needed for v1 list sizes.
- When ToDo saves, it already raises its own reload through the watcher; additionally
  `SpecTodoViewModel` raises `Saved(path)` which the refresher listens to so progress updates
  without waiting for the file system event.

## Specs page

### `SpecsViewModel` (Presentation, singleton; `INavigationAware`, `IConfirmNavigationAway`)

- Holds `ISpecWorkingSet`, the file tree, `NewSpecPanelViewModel? NewSpec`, and
  `SpecEditorPaneViewModel Editor`.
- **File tree:** the Epic 32 tree code (`SpecTree`, `SpecFileNodeViewModel`, filter, counter,
  folder choice, `RefreshSpecFiles`) moves from `SpecTodoViewModel` into a reusable
  `SpecFileTreeViewModel` that `SpecsViewModel` owns. `SpecFileNodeViewModel` gains
  `IsInWorkingSet`. Spec-folder state (`SpecFolder`, `ShowSpecFiles`) moves from
  `SpecTodoWorkspaceState` to a new `SpecsWorkspaceState`; migrate on first read.
- **Commands:** `AddToWorkingSet(node)`, `AddFolderToWorkingSet(node)`, `AddFromFile`,
  `RemoveEntry`, `MoveEntryUp/Down`, `ClearWorkingSet`, `ActivateEntry`, `OpenInToDo`,
  `LocateMissing`, `NewSpec`, `OpenInExplorer`.
- `IConfirmNavigationAway` reflects `Editor.HasUnsavedChanges`.

### `NewSpecPanelViewModel`

- `Name`, `Slug` (computed via `SpecSlug.From`), `Template` (`SpecTemplateKind`), `Location`
  (defaults `specs/<slug>/`, stops tracking the slug once the user edits it), `Conflicts`
  (existing target files), `CanCreate`.
- `CreateAsync`: renders templates from `SpecTemplates`, writes via `ISpecFileService.WriteNewAsync`
  (new method: fails if the file exists; creates the directory), then `AddRangeAsync` +
  `SetActiveAsync(tasks.md)` + opens in the Editor pane.
- Line endings: a small `EditorConfigReader.GetEndOfLine(path)` (Core) if not already present;
  default `\n`.

### `SpecTemplates` (Core)

Embedded resources `Paarde.Core/SpecTodo/Templates/{requirements,design,tasks,blank}.md` with
`{{Name}}` and `{{Date}}` placeholders, modelled on `specs/spec-todo/*.md`'s headings (Status,
Context, Goals, Non-goals, Requirements, NFRs, Acceptance criteria, Open questions /
Summary, Data flow / Epics with `- [ ] T1 …`). Plain `string.Replace`; no template engine.

### `SpecEditorPaneViewModel`

- `FilePath`, `Text`, `OriginalText`, `Encoding` info from `ISpecFileService.ReadAsync`,
  `HasUnsavedChanges`, `IsPreview`, `IsReadOnly` + `ReadOnlyReason` (R6.5), `DocumentBlocks`
  (for preview, via `MarkdownBlockParser`), `InfoBar` state for conflict / external change.
- `SaveAsync` → `ISpecFileService.WriteAtomicAsync(path, text, expectedOriginal)`; on
  `SpecFileConflictException` show the R6.3 `InfoBar`.
- R6.5: `SpecTodoViewModel` exposes `PendingChangesPath` (null when clean) and a
  `PendingChangesChanged` event; the pane is read-only while it equals `FilePath`.
- The view binds `Text` to the front end's `CodeEditor` with language `markdown`. In WinUI this is
  one more Monaco instance; it's created lazily the first time the Editor pane is shown.

### Views

- `Paarde.Avalonia/Views/SpecsView.axaml` and `Paarde.WinUI/Views/SpecsView.xaml`: three columns
  with `GridSplitter`s; working list is a `ListBox` / `ListView` with drag reorder, each row
  showing name, relative path, `N of M` and a thin `ProgressBar`, a Missing badge and an active
  indicator. File tree reuses the Epic 32 tree templates (moved to a shared `SpecFileTreeControl`
  in each front end). Editor pane: header (file name, `•`, Preview toggle, Save, Revert, Open in
  Explorer), `InfoBar`, `CodeEditor` / `MarkdownDocumentView`. New Spec panel slides in above the
  working list.
- UIA names: `WorkingList`, `WorkingListEntry_<file>`, `AddFromFile`, `NewSpec`, `NewSpecName`,
  `NewSpecTemplate`, `NewSpecCreate`, `SpecFilesTree`, `SpecEditor`, `SpecEditorSave`,
  `SpecEditorPreview`.

## ToDo page changes (`SpecTodoViewModel` / `SpecTodoView`)

- Subscribe to `ISpecWorkingSet.ActiveChanged` and load the new path if it differs from
  `OpenSpecPath`. `ISpecWorkingSet.Active` is now the only thing that decides which spec is open.
  Stop reading and writing `SpecTodoWorkspaceState.SpecPath` and `ExtraSpecPaths` (R3.7). Leave
  the properties in place so existing settings JSON still deserializes. `ActiveChanged` to null
  unloads the spec and shows the empty state.
- Remove the Spec files pane, Choose Folder, Browse…, and their commands/tests (they move to
  Specs). Keep `ShowDocument` / `DocumentAsSource` and the document pane.
- Add `WorkingSetEntries` (the shared collection) and `SelectedWorkingSetEntry` bound to a
  `ComboBox` at the top; setting it calls `SetActiveAsync` and reverts the selection if that
  returns false.
- Empty state (R7.4) when `Entries` is empty; buttons navigate to Specs (the second one passes a
  `"new"` navigation parameter so Specs opens the New Spec panel).
- `PageTitle` → `ToDo` / `ToDo •`; resource strings renamed; palette entries renamed (R1.3).
- `Saved(path)` event and `PendingChangesPath` for the Specs page (above).

## Navigation and registration

- `PageService.Configure<SpecsViewModel, SpecsView>()` in both front ends.
- `AddPaardePresentation`: `ISpecWorkingSet`, `SpecsViewModel`, `IActiveSpecGuard`,
  `SpecProgressRefresher` as singletons.
- `CommandPaletteViewModel`: add **Go to Specs**, **Specs: New Spec…**,
  **Specs: Add Spec to Working List…**; rename the three Spec ToDo entries.
- `SelectedNavigationItemToHeaderConverter` needs no change (it reads `Content`).

## Testing

- **Core:** `SpecProgressCalculatorTests` (matches ToDo header counts on this repo's
  `specs/*/tasks.md`), `SpecSlugTests`, `SpecTemplatesTests` (every template renders, has no
  leftover `{{`, parses with `SpecParser`, round-trips), `SpecFileService.WriteNewAsync` tests.
- **Presentation:** `NavIconsTests` (R2.4), `SpecWorkingSetTests` (add / dedupe / remove-active /
  move / separate list per directory in memory / nothing written to settings / guard cancel),
  `SpecsViewModelTests` (tree add, add folder confirm, new spec flow, editor save / conflict /
  external change / read-only while ToDo pending), updated `SpecTodoViewModelTests` (follows
  active entry, switcher revert on cancel, empty state; delete the moved tree tests or move them
  to `SpecFileTreeViewModelTests`), `CommandPaletteViewModelTests`.
- **Fakes:** `FakeDialogService.ChooseAsync`, `FakeSpecFileService.WriteNewAsync`,
  `FakeActiveSpecGuard`.
- **WinUI UI tests:** rename "Spec ToDo" → "ToDo" in `PageChecks` and the T20/T30/T33 tests (the
  file-tree test moves to the Specs page); add Specs to both modes' smoke tests; add
  `Specs_SelectingAnEntryLoadsItInToDo` and `Specs_NewSpecCreatesFilesAndActivatesTasks`.
- **Manual:** icon check in light / dark / high contrast with the pane collapsed and expanded;
  AC-2…AC-7 in Avalonia.

## Risks

- **Font rendering differences.** Skia (Avalonia) and DirectWrite (WinUI) may place the glyph a
  pixel apart; tune with one shared size resource plus a per-front-end margin if needed.
- **Two writers.** Editor pane and ToDo both write the same file; R6.5 makes them mutually
  exclusive while ToDo has pending changes, and both paths are conflict-checked.
- **Moving the file tree** churns Epic 32 code and tests. Doing it as a pure move first (T9)
  before adding behaviour keeps the diff reviewable.
