# Design — Spec ToDo page

Companion to `requirements.md` in this directory. Implements R1–R9.

## Summary

Three layers, following the existing one-way dependency rule
(`front end → Paarde.Presentation → Paarde.Core`):

| Layer | New pieces |
| --- | --- |
| `Paarde.Core` | Spec engine (model, `SpecParser`, `SpecSerializer`, `SpecEditor`), a C# port of the Rider plugin's Kotlin. `SpecFileService` (read / atomic write with encoding preserved), `SpecFileDiscovery`, `ISpecFileWatcher`. |
| `Paarde.Presentation` | `SpecTodoViewModel` (page), `SpecTodoItemViewModel` (row), `SpecTodoItemEditorViewModel` (inline editor), `SpecTodoSettingsKeys` / `SpecTodoWorkspaceState`. Command-palette entries. |
| Front ends | `SpecTodoView` in `Paarde.Avalonia` and `Paarde.WinUI`, page + nav registration, the `.md` filter on the file picker. |

The engine port is deliberately close to line-for-line so the Rider plugin's tests port with it
and both implementations can be fixed in step. Everything around it (persistence, file I/O,
watching, UI) is Paarde-native.

## Data flow

```
disk ──SpecFileService.Read──▶ (text, encoding) ──SpecParser.Parse──▶ SpecDocument
                                                                         │
                         SpecEditor ops (toggle/add/move/…) ◀── SpecTodoViewModel commands
                                                                         │
disk ◀──SpecFileService.WriteAtomic── SpecSerializer.Serialize ◀── Save ─┘
```

`SpecDocument` is a tree whose pre-order traversal is exactly the source lines. Edits mark items
`Modified` or set `StructureModified`; the serializer re-renders only modified item lines and
copies every other line from the source, which is what makes the round-trip lossless (NFR-2).

## `Paarde.Core`

All new engine files go in a `Paarde.Core/SpecTodo/` folder (namespace
`Paarde.Core.SpecTodo`), so the eight engine types sit together instead of being spread across
`Models/` and `Helpers/`.

### Model — `SpecTodo/SpecDocument.cs`

Kotlin → C# mapping:

| Kotlin | C# |
| --- | --- |
| `enum ItemKind(displayName, pluralName, prefix)` | `enum SpecItemKind` + `SpecItemKindInfo` static (`DisplayName`, `PluralName`, `Prefix`, `FromPrefix`) |
| `sealed interface ItemStyle` with `Heading` / `Checkbox` data classes | `abstract record SpecItemStyle`; `sealed record HeadingStyle(int Level, string Leading, bool HasCheckbox)`, `sealed record CheckboxStyle(string Indent, string Marker)` |
| `sealed class SpecNode`, `TextLine`, `SpecItem` | `abstract class SpecNode { SpecItem? Parent { get; internal set; } }`, `sealed class TextLine`, `sealed class SpecItem` |
| `SpecItem.Status { DONE, OPEN, PARTIAL, NONE }` | `enum SpecItemStatus` |
| `Sequence<SpecItem>` | `IEnumerable<SpecItem>` with `yield return` |
| `internal set` | `internal set` (Core.Tests gets `InternalsVisibleTo`, which already exists for other Core internals; checked during T1) |

`SpecItem` keeps the same members: `Style`, `Kind`, `Title`, `Checked` (`bool?`),
`CheckedChar`, `PrefixRaw`, `ExplicitKind`, `OriginalLine`, `SourceLine` (0-based), `Modified`,
`Children`, `ChildItems`, `Descendants()`, `CheckableItems()`, `Status`, `Path()`. `SpecDocument`
keeps `Root`, `LineSeparator`, `TrailingNewline`, `StructureModified`, `IsModified`,
`AllItems()`, `Progress()`.

One addition: `SpecItem.Key`, a stable string for expansion state and selection restore,
built from the path of `Kind:Title` segments plus an occurrence index among same-titled siblings.
It is computed, not stored, so it changes on rename (acceptable: a renamed item just loses its
remembered expansion).

### `SpecTodo/SpecParser.cs`, `SpecSerializer.cs`, `SpecEditor.cs`

SF-13 (plain list items) is a Paarde-only extension: `CheckboxStyle` gains `HasBox` (false for
a plain item, which parses as `Checked = false`). The parser tries `PlainList` after the task-list
pattern, skipping thematic breaks and lines whose parent is a boxed task-list item. The
serializer writes the box when `HasBox`, when checked, or when the parent's line has a box
(`WritesBox`); otherwise an unchecked plain item renders as its original line, so check → uncheck
leaves nothing pending. The editor needed no changes: plain items are ordinary checkable items.


Straight ports. Points to keep:

- Regexes are compiled `static readonly Regex` with `RegexOptions.CultureInvariant` and a
  match timeout (`TimeSpan.FromMilliseconds(250)`) as a second guard behind the anchored,
  trim-in-code patterns the Kotlin already uses to avoid backtracking (NFR-3).
- Kotlin's `text.split('\n')` keeps empty trailing segments; the port uses
  `text.Split('\n')` and drops the last element when the text ends with `\n`, exactly as the
  Kotlin does. Lines keep their `\r` for CRLF documents.
- `SpecSerializer.Serialize` uses a `StringBuilder`; `RenderLine` is public (the editor and the
  view model's "modified line preview" tooltip use it).
- `SpecEditor` operations return `bool` / the new `SpecItem` as in Kotlin. Add `CanMove`,
  `CanIndent`, `CanOutdent`, `CanAddChildAsHeading(SpecItem)` (parent is a heading of level < 6)
  for command `CanExecute`.

### `Services/SpecFileService.cs` (+ `Contracts/Services/ISpecFileService.cs`)

```csharp
public sealed record SpecFileSnapshot(string Path, string Text, FileEncodingInfo Encoding, DateTime LastWriteUtc);

public interface ISpecFileService
{
    Task<SpecFileSnapshot> ReadAsync(string path, CancellationToken ct = default);
    // Writes text with the snapshot's encoding/BOM. Throws SpecFileConflictException when the
    // file's current text differs from expected.Text (R7.3), so callers never overwrite blindly.
    Task<SpecFileSnapshot> WriteAsync(SpecFileSnapshot expected, string newText, CancellationToken ct = default);
}
```

- Read: `FileEncodingDetector.Detect` then decode with that encoding (BOM stripped from `Text`,
  re-emitted on write).
- Write: re-read and compare with `expected.Text`, write to `<name>.<random>.tmp` in the same
  directory, then `File.Replace` (or `File.Move(overwrite: true)` when the target is gone),
  so the replace is atomic on the same volume (R6.3). Read-only files surface as
  `UnauthorizedAccessException` → R6.7 message.
- The serializer already emits the document's own line separators, so the service never rewrites
  newlines.

### `Helpers/SpecFileDiscovery.cs`

`static IReadOnlyList<string> Discover(string workingDirectory)` implementing R2.1: checks the
fixed root names, then walks `specs/` and `.kiro/specs/` with `GitIgnoreMatcher`, skipping
ignored paths, capped at 500 results and depth 6. Returns absolute paths, sorted: `tasks.md`
under `specs/` first (by folder name), then other `specs/` files, then root files. Pure apart from
the directory walk; tested with `TempDirectory`.

`static IReadOnlyList<string> DiscoverAll(string root)` implements R8.2: every `*.md` /
`*.markdown` under `root`, skipping hidden folders other than `.kiro`, `SkippedFolders` and
gitignored paths, capped at 2,000 results and depth 16. Sorted by `RankOf` (R8.7):
0 `tasks.md`, 1 under `specs/`, 2 root well-known names, 3 everything else, then by relative
path, so the first result matches what `Discover` would have opened.

### `Helpers/MarkdownBlockParser.cs` (+ `Models/MarkdownBlock.cs`)

R9.2. `Parse(string?)` splits a whole document into `MarkdownBlock(Kind, Line, EndLine, Level,
Spans, Text, Marker, Checked, IsHeader)` records: `Heading`, `Paragraph`, `ListItem`, `Code`,
`Quote`, `Rule`, `TableRow`. Inline content goes through `MarkdownInlineParser.ParseSpans` (made
public); links become their text. Not CommonMark - it covers what specs use. Every block keeps
its 0-based source line range, and `IndexOfLine(blocks, line)` finds the block holding a line,
which is how the pane follows the checklist's selection (R9.3).

### `Services/SpecFileWatcher.cs` (+ `ISpecFileWatcher`)

Wraps one `FileSystemWatcher` on the spec's directory with a filename filter, raising
`Changed` / `Deleted` / `Renamed(newPath)` events on a background thread. Also watches for the
atomic-replace pattern editors use (delete + rename onto the name) and reports it as `Changed`.
The view model ignores the events its own `WriteAsync` causes by comparing the re-read text with
the text it just wrote, rather than by a time-window flag (robust to slow file systems).
Registered transient; the view model owns and disposes one instance.

## `Paarde.Presentation`

### `ViewModels/SpecTodoViewModel.cs`

DI **singleton**, like `TerminalViewModel`, so pending changes and the watcher survive
navigating away and back (the navigation frame caches the view, but transient VMs would still be
re-created on some paths). Implements `INavigationAware`, `IConfirmNavigationAway`,
`IDisposable`.

Dependencies: `ISpecFileService`, `ISpecFileWatcher` (factory `Func<ISpecFileWatcher>`),
`ILocalSettingsService`, `IWorkingDirectoryContext`, `IFilePickerService`, `IDialogService`,
`INavigationService`, `IUiDispatcher`, `ILogger<SpecTodoViewModel>`.

State (observable):

| Property | Purpose |
| --- | --- |
| `WorkingDirectoryPath` | as other VMs (settings read + `IWorkingDirectoryContext.Changed`) |
| `AvailableSpecs` (`ObservableCollection<SpecFileOption>`) / `SelectedSpec` | picker (R2.1–R2.3); `SpecFileOption(string FullPath, string DisplayPath)` |
| `RootItems` (`ObservableCollection<SpecTodoItemViewModel>`) | what the tree binds to, already filtered / grouped |
| `SelectedItem` | drives command `CanExecute` |
| `ViewMode` (`Hierarchy` / `ByKind`), `Filter` (`All` / `Open` / `Done`), `SearchText` | R3.2, R3.5, R3.6 |
| `DoneCount`, `TotalCount`, `ProgressPercent`, `ProgressText` | R3.7 |
| `HasPendingChanges` (`IConfirmNavigationAway.HasUnsavedChanges`), `AutoSave` | R6 |
| `ExternalChangePending`, `CanUndoSave` | R7.2, R6.6 |
| `StatusMessage`, `StatusSeverity` | the page `InfoBar`, same as other pages |
| `EmptyStateMessage` | R2.4 |
| `Editor` (`SpecTodoItemEditorViewModel?`) | inline editor panel, null when closed (R5.7) |

Commands: `BrowseCommand`, `OpenInExplorerCommand`, `OpenItemInExplorerCommand`,
`ReloadCommand`, `SaveCommand`, `RevertCommand`, `UndoSaveCommand`, `KeepMineCommand`,
`ToggleCheckedCommand(item)`, `MarkDoneCommand`, `MarkNotDoneCommand`, `AddItemCommand`,
`AddChildCommand`, `EditCommand`, `DeleteCommand`, `MoveUpCommand`, `MoveDownCommand`,
`IndentCommand`, `OutdentCommand`, `ExpandAllCommand`, `CollapseAllCommand`.

Every mutating command follows one path:

```csharp
private void Edit(Func<SpecEditor, bool> op)
{
    if (_editor is null || !op(_editor)) return;
    RebuildRows(preserveSelectionKey: SelectedItem?.Key);
    if (AutoSave) _ = SaveAsync();
}
```

`RebuildRows` regenerates the row view models from the `SpecDocument` (cheap: specs are small,
and rebuilding avoids a diffing layer). Expansion comes from the persisted collapsed-key set, so
rebuilds don't visibly collapse anything.

Load path: `OpenSpecAsync(path)` → `ReadAsync` on a background task → `SpecParser.Parse` →
back on the UI thread set `_snapshot`, `_document`, `_editor`, rebuild rows, (re)start the
watcher, persist `SelectedSpec`.

Watcher path (R7): events → `IUiDispatcher.Post` → debounce 300 ms with an `IUiTimer` →
re-read. Text equal to `_snapshot.Text` → ignore (our own write). Otherwise, no pending changes →
reload keeping selection; pending changes → `ExternalChangePending = true`.

Save path (R6, R7.3): `Serialize` → `WriteAsync(_snapshot, text)`. On
`SpecFileConflictException` → `ExternalChangePending = true` and `ConfirmAsync` "The spec changed
on disk. Overwrite it?"; confirm retries with the fresh snapshot as `expected`. On success keep
`_preSaveSnapshot` for Undo Save (R6.6), then reload from the written text.

Navigation to a line (R3.9): `INavigationService.NavigateTo(typeof(ExplorerViewModel).FullName,
new LspLocation(path, new LspPosition(item.SourceLine, 0)))`. New or moved items have no
`SourceLine` until saved; for those the command is disabled with a tooltip "Save to locate".

#### Spec folder, file tree and document (R8, R9)

- Takes `IFolderPickerService`. `SpecFolderPath` is the chosen folder (`SpecTodoWorkspaceState.SpecFolder`)
  if it exists, else the working directory; `HasCustomSpecFolder`.
- `ChooseSpecFolderCommand` / `UseWorkingDirectoryFolderCommand` → `SetSpecFolderAsync(string?)`:
  persist, re-scan, keep the open spec if it is under the new folder, else open the folder's
  first spec (asking first if there are pending changes).
- `AvailableSpecs` / `SelectedSpec` stay the underlying model (the R2 tests are unchanged);
  `RebuildSpecTree()` builds `SpecTree` (`SpecFileNodeViewModel` folders and files from each
  option's `DisplayPath`, now relative to the spec folder; outside files under **Other files**)
  and applies `SpecFileFilter`. `SelectedSpecNode` ↔ `SelectedSpec` are kept in step, with a
  guard flag so selecting from code doesn't re-open the file. Collapsed folders are tracked in a
  set so rebuilds keep expansion.
- `UpdatePendingState` also computes the document text (serialized document when modified, else
  the snapshot) and, when it changed, sets `DocumentText` and `DocumentBlocks`.
- `SelectedSourceLine` is the selected row's `SourceLine` while the row `CanLocate`, else -1.
- `ShowSpecFiles`, `ShowDocument`, `DocumentAsSource` (with radio-friendly
  `IsDocumentRenderedMode` / `IsDocumentSourceMode`) persist to the workspace state;
  `IsDocumentPaneVisible = ShowDocument && HasDocument`.

### `ViewModels/SpecFileNodeViewModel.cs`

A folder (`Path` = relative folder path) or file (`File` = the `SpecFileOption`) row:
`Name`, `Children`, `IsExpanded` (reported to the page VM unless set silently), `ToolTip`.

### `ViewModels/SpecTodoItemViewModel.cs`

A thin row over one `SpecItem` (never owns state the model doesn't):

`Item`, `Key`, `Title`, `KindName`, `KindBadge` (short label, e.g. "Epic"), `IsChecked`
(`bool?` — three-state from `Status`; setter calls back into the page VM's toggle),
`IsDone`, `IsModified`, `CounterText` (`"3/5"` or empty), `PathText` (for By-Kind view),
`IsExpanded` (two-way, writes the collapsed-key set), `Children`.

Group-by-Kind headers are `SpecTodoItemViewModel`s with `Item = null`, `IsGroupHeader = true`,
title = plural kind name and a counter; their checkbox is hidden.

### `ViewModels/SpecTodoItemEditorViewModel.cs`

`Mode` (`AddSibling` / `AddChild` / `Edit`), `Title`, `Kind`, `AvailableKinds`, `AsHeading`,
`CanChooseHeading`, `CommitCommand`, `CancelCommand`. Commit validates a non-blank title and
calls back into the page VM. Inline rather than a dialog because `IDialogService` has no input
dialog, and an inline panel needs no new per-front-end contract.

### Settings — `Services/SpecTodoSettingsKeys.cs`

One key, `"SpecTodoWorkspaces"`, holding `Dictionary<string, SpecTodoWorkspaceState>` keyed by
normalized working-directory path:

```csharp
public sealed class SpecTodoWorkspaceState
{
    public string? SpecPath { get; set; }
    public List<string> ExtraSpecPaths { get; set; } = new();   // R2.2 browsed files
    public bool AutoSave { get; set; }
    public SpecTodoFilter Filter { get; set; }
    public SpecTodoViewMode ViewMode { get; set; }
    public List<string> CollapsedKeys { get; set; } = new();     // per spec, prefixed "<specPath>|"
    public string? SpecFolder { get; set; }                      // R8.1, null = working directory
    public bool ShowSpecFiles { get; set; } = true;               // R8.6
    public bool ShowDocument { get; set; } = true;                // R9.4
    public bool DocumentAsSource { get; set; }                    // R9.2
}
```

Writes are debounced (expansion toggles can come in bursts) through the existing serialized
`LocalSettingsService`.

### File picker filter

`IFilePickerService` gains an overload
`Task<IReadOnlyList<string>> PickFilesAsync(FilePickerRequest request)` with
`FilePickerRequest(string Title, bool AllowMultiple, IReadOnlyList<FileTypeFilter> Filters)`.
The existing parameterless method stays (Prompt page) and forwards with its current title. Both
front ends' implementations and `FakeFilePickerService` are updated.

### Explorer navigation parameter

`ExplorerViewModel.OnNavigatedTo` gains a branch: `parameter is LspLocation location &&
File.Exists(location.FilePath)` → `NavigateToLocation(location)`. The existing `string` branch is
unchanged.

### Command palette

`CommandPaletteViewModel` registry gains `GoTo("Spec ToDo", typeof(SpecTodoViewModel))` plus two
commands that delegate to the singleton's `SaveCommand` / `ReloadCommand` and use their
`CanExecute` for the palette's existing disabled-not-hidden rendering (`specs/command-palette` R2.4).

## Front ends

Same structure in both; the WinUI view mirrors the Avalonia one the way every other page does.

Layout (R8, R9): a folder bar on top, then three resizable panes. The original single-column
layout below is now the middle pane, with the picker row replaced by the folder bar.

```
[Spec files] 📁 ~/Projects/Paarde   [Choose Folder…][Use Working Directory][Browse…][Open in Explorer][Document]
┌─────────────────┬┬──────────────────────────────┬┬──────────────────────────────┐
│ [Filter files…] ││ progress / toolbars / InfoBar ││ specs/x/tasks.md (◉Rendered ○Source) │
│ 4 Markdown files⟳││ ▾ ☑ Epic Spec Engine    5/5   ││ # Implementation tasks        │
│ ▾ 📁 specs       ││   ☐ Task Parse …              ││ ☑ T1 Model types …            │
│   ▾ 📁 demo      ││                               ││ ▌☐ T2 Parse …  (highlighted)  │
│      📄 tasks.md ││                               ││                               │
│ 📄 ROADMAP.md    ││ inline editor                 ││                               │
└─────────────────┴┴──────────────────────────────┴┴──────────────────────────────┘
```

- `MarkdownDocumentView` (a `StackPanel` control in each front end's `Controls/`) renders
  `DocumentBlocks`, one `Border` per block, and on `HighlightLine` changes tints the matching
  block with the accent colour and brings it into view after layout. Avalonia uses
  `SelectableTextBlock` and `MarkdownTextBlock.BuildRun`; WinUI uses `TextBlock`
  (`IsTextSelectionEnabled`) and the shared `MarkdownTextBlock.AppendSpans`.
- Splitters are `GridSplitter` (Avalonia) / toolkit `GridSplitter` (WinUI). A hidden pane's
  column is set to width 0 in code-behind and its last width restored when it comes back.

Original single-pane layout (top to bottom):

```
┌──────────────────────────────────────────────────────────────────────┐
│ [specs/spec-todo/tasks.md ▾] [Browse…] [Open in Explorer]            │  picker row
│ ████████████░░░░░░░░  12 of 31 done (39%)                            │  progress
│ [Save][Revert][Undo Save] [Auto-save ☐] │ [+Add][+Child][Edit][Del]  │
│ [↑][↓][→][←] │ [Hierarchy|By Kind] [All|Open|Done] [🔍 search…]      │  CommandBar
│ InfoBar (status / external change / errors)                          │
├──────────────────────────────────────────────────────────────────────┤
│ ▾ ☑ Epic  Spec Engine                                       5/5      │
│   ▾ ◩ Feature  Model & Parser                               3/4      │
│       ☑ Task  Model types …                                          │
│       ☐ Task  Parse headings …                                •      │  tree
├──────────────────────────────────────────────────────────────────────┤
│ Inline editor: [Title ______________] [Kind ▾] (◉ Task-list ○ Heading) [Add] [Cancel] │
└──────────────────────────────────────────────────────────────────────┘
```

- **Avalonia:** `TreeView` with a `TreeDataTemplate` over `Children`, `IsExpanded` bound via
  `TreeViewItem` style setter. Three-state `CheckBox` with `IsThreeState="False"` but
  `IsChecked` bound to `bool?` (display-only indeterminate; clicks go through the command so a
  click on a partial group means "check all"). Kind badge is a small `Border` using theme
  tokens. Title uses the existing `MarkdownTextBlock`. Done rows use a style class
  (`Opacity` + strikethrough `TextDecorations`). Keys: `KeyBinding`s on the `TreeView` for
  `Space`, `F2`, `Delete`, `Enter`, `Tab`, `Shift+Tab`, `Alt+Up/Down`; `Ctrl+S` on the page.
  `Tab` is handled in `KeyDown` (with `e.Handled`) so it doesn't move focus.
- **WinUI:** `TreeView` in `ItemsSource` mode with an `x:Bind` `DataTemplate` of
  `TreeViewItem` (`ItemsSource="{x:Bind Children}"`, `IsExpanded` two-way), `CommandBar` with
  `AppBarButton`s / `AppBarToggleButton`, `KeyboardAccelerator`s for the same keys. Context
  menu via `MenuFlyout` on the item template.
- Nav item: `Content="Spec ToDo"`, icon `SymbolIcon Symbol="List"` (WinUI) /
  `SymbolIconSource Symbol="List"` (FluentAvalonia); added after Explorer in both `ShellView`s,
  so it appears in both interface modes (Flow/Wizard inserts its items ahead of these).
- `PageService.Configure<SpecTodoViewModel, SpecTodoView>()` and the view's DI registration in
  both `App` classes.

## Testing approach

- **Core.Tests — `SpecTodo/SpecEngineTests.cs`:** port all of the Rider plugin's
  `SpecEngineTest.kt` (round-trip incl. CRLF / fences / tabs / odd whitespace, hierarchy and kind
  inference, AC-1..AC-4 editor operations, indent / outdent, 5,000-line performance) plus:
  a round-trip property test over every `*.md` in this repo (AC-5), and a pathological long-line
  input that must parse within the NFR-3 budget.
- **Core.Tests — `SpecFileServiceTests`, `SpecFileDiscoveryTests`, `SpecFileWatcherTests`:**
  UTF-8 BOM / UTF-16 / CRLF preserved, conflict detection, atomic write leaves no temp file,
  read-only error, discovery ordering and gitignore filtering, watcher reports
  change / delete / rename (with a generous timeout; Linux inotify and Windows both).
- **Presentation.Tests — `SpecTodoViewModelTests`:** with `FakeSpecFileService`,
  `FakeSpecFileWatcher`, existing fakes for settings / dialog / navigation / dispatcher. Covers
  load + restore per working directory, filter / search / by-kind row shapes, toggle propagation,
  every editing command's `CanExecute`, auto-save, save conflict flow, external change with and
  without pending changes, Undo Save, navigate-away guard, and Explorer navigation parameter.
- **R8 / R9:** `SpecFileServiceTests` covers `DiscoverAll` (recursion, ranking, skipped / hidden
  / gitignored folders); `MarkdownBlockParserTests` covers every block kind and `IndexOfLine`;
  `SpecTodoViewModelTests` covers the tree shape and filter, opening from a node, Choose Folder /
  Use Working Directory, and the document text / selected line following edits and selection.
- **Presentation.Tests — `ExplorerViewModelTests`:** the new `LspLocation` parameter branch, and
  a regression guard that the `string` branch is unchanged.
- **WinUI.UiTests:** `PageChecks` gains the Spec ToDo page in both modes (opens, has UIA names,
  no layout overflow); one flow test that checks an item and saves.
- **Manual:** open this repo's `ROADMAP.md` and `specs/*/tasks.md` in both front ends; check off,
  edit, save, confirm `git diff` shows only the intended lines.

## Risks

- **TreeView + rebuild-on-edit flicker / lost focus.** Mitigation: restore `SelectedItem` by key
  after every rebuild and re-focus the tree; if flicker is visible on large specs, switch
  `RebuildRows` to an in-place reconcile by key (contained to one method).
- **FileSystemWatcher reliability** differs per OS and for network drives. Mitigation: Save's
  conflict check (R7.3) is the backstop, so a missed event can't cause silent data loss.
- **Two implementations of the engine** (Kotlin and C#) can drift. Mitigation: shared test
  cases; any engine bug fix is noted in both repos' changelogs.
