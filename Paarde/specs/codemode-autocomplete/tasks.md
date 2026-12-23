# Code Mode Autocomplete

Code mode's editor in Paarde.Avalonia gets autocomplete. When the user types `.`, a popup opens next to the caret and lists the members that make sense at that point. The user can move through the list with the Up and Down arrow keys or click an item with the mouse. Enter or Tab inserts the selected item, and Escape closes the popup without changing anything. This saves typing and cuts down on typos while editing in Code mode. The logic that builds, filters and tracks the selection lives in `Paarde.Presentation` so xunit tests can cover it without a UI. `Paarde.Avalonia` only draws the popup and passes keys and clicks to the view model, which keeps the Core ← Presentation ← Avalonia dependency rule.

## Tasks

- [x] T1: Add an `ICompletionProvider` interface in `Paarde.Presentation` (or Core) that takes the document text and caret offset and returns a list of `CompletionItem` records (display text, text to insert, kind). Register it in `AddPaardePresentation()`.
  - Test: the DI container resolves `ICompletionProvider`, and `PresentationAssemblyReferenceTests` still passes.
- [x] T2: Write a first `ICompletionProvider` that finds the identifier just before the `.` and returns members for it (for example, words found in the open document and known members of the file's language). It returns an empty list when nothing matches.
  - Test: for `foo.` with `foo.Bar` and `foo.Baz` elsewhere in the text, the provider returns `Bar` and `Baz`. For a `.` inside a number such as `1.5`, it returns nothing.
- [x] T3: Add a `CompletionViewModel` in `Paarde.Presentation` with `IsOpen`, `Items`, `SelectedIndex`/`SelectedItem`, and commands `Open`, `MoveUp`, `MoveDown`, `Commit` and `Cancel`.
  - Test: after `Open` with 3 items, `IsOpen` is true and `SelectedIndex` is 0. `Cancel` sets `IsOpen` to false and leaves the document unchanged.
  - Done 2026-12-23: `ViewModels/CompletionViewModel.cs` + `CompletionViewModelTests`. `MoveUp`/`MoveDown` are empty until T4; `Commit` only closes until T5. Not in DI: each editor creates its own (T7).
- [x] T4: Arrow key navigation in `CompletionViewModel`: `MoveDown` moves the selection forward and `MoveUp` moves it back, both stopping at the first and last item (no wrap).
  - Test: from index 0, `MoveUp` stays at 0. From the last index, `MoveDown` stays at the last index. `MoveDown` twice from 0 gives 2.
  - Done 2026-12-23: `MoveUp`/`MoveDown` clamp `SelectedIndex` to the list. They do nothing while the popup is closed or the list is empty, so the selection stays at -1. Four tests in `CompletionViewModelTests`.
- [x] T5: `Commit` returns the text edit to apply (the range from the start of the partial word after `.` to the caret, replaced with the selected item's text to insert), then closes the popup.
  - Test: with document `foo.Ba|` and `Bar` selected, the result is `foo.Bar|`, the caret sits after `Bar`, and `IsOpen` is false.
- [x] T6: Filter as you type. While the popup is open, each typed letter narrows `Items` to entries that start with what has been typed after the `.` (case-insensitive). Backspacing past the `.`, or a list that ends up empty, closes the popup.
  - Test: items `Bar`, `Baz`, `Qux`. Typing `b` leaves `Bar` and `Baz`. Typing `bz` leaves nothing and closes the popup. Deleting the `.` closes the popup.
  - Done 2026-12-23: `CompletionViewModel.Filter(documentText, caretOffset)`, which the editor calls after each text change while the popup is open (wired up in T7/T8). It always filters the full list from `Open`, so backspacing a letter widens the list again. It matches on `InsertText` and resets the selection to the first match. `PartialWordStart` is shared with `Commit`. Seven tests in `CompletionViewModelTests`.
- [x] T7: In the Code mode editor view in `Paarde.Avalonia`, typing `.` calls the provider and opens a popup (an AvaloniaEdit `CompletionWindow` or a `Popup` with a `ListBox`) placed at the caret and bound to `CompletionViewModel`.
  - Test (headless Avalonia): typing `foo.` into the editor shows the popup with the expected items.
- [x] T8: Keyboard handling in the editor while the popup is open: Up and Down call `MoveUp` and `MoveDown`, Enter and Tab call `Commit`, and Escape calls `Cancel`. The editor itself must not get those keys, so no newline, tab character or caret move happens.
  - Test (headless): after `foo.`, pressing Down then Enter inserts the second item, and the document contains no newline after it. Pressing Tab does the same with no tab character added.
- [x] T9: Mouse selection: clicking an item selects it and double-clicking (or a single click, matching the editor's convention) commits it. Hovering does not change the selection. Clicking outside the popup closes it without inserting anything.
  - Test (headless): clicking the third item and committing inserts that item. A click outside closes the popup and leaves the text unchanged.
- [x] T10: Once all tasks are done, `Paarde.slnx` builds with 0 warnings and test pass counts don't drop compared with the baseline. Add a short note about autocomplete to the Code mode section of the README or ARCHITECTURE.
