# Requirements — Spec ToDo page

## Status

Draft, 2026-12-03. Proposed as Epic 32 (`ROADMAP.md`). Not started. Ported from the
SpecToToDoList JetBrains Rider plugin (`~/Projects/RiderExtensions/SpecToToDoList`, `SPEC.md`
there), which is the reference implementation for everything in "Spec format" below.

**Goal:** a new **Spec ToDo** page, in both front ends, that opens a Markdown spec (a
`tasks.md`, `SPEC.md`, `ROADMAP.md`, …) and shows it as a hierarchical checklist the user can
check off and edit. The spec file stays the single source of truth: every change made in the list
is written back into the Markdown with minimal edits, and anything the page doesn't understand is
preserved byte-for-byte.

## Context and current state

Confirmed by direct inspection, 2026-12-03:

- Paarde itself is built spec-first: every epic has `specs/<feature>/requirements.md`,
  `design.md` and `tasks.md`, and `tasks.md` is a GFM task list (`- [x] T1 …`). Today the only way
  to see or tick those off is to edit the Markdown by hand in Explorer.
- The Rider plugin's engine (`SpecParser`, `SpecSerializer`, `SpecEditor`, ~500 lines of Kotlin
  plus ~360 lines of tests) has no IDE dependencies and ports directly to C#. Its UI and service
  layer are IntelliJ-specific (Document API, `CheckboxTree`, `WriteCommandAction` undo) and are
  re-designed here for Paarde's MVVM split rather than ported.
- Page plumbing already exists for a new page: `PageService.Configure<TViewModel, TView>()` in each
  front end, a `NavigationViewItem` in each `ShellView`, a "Go to `<Page>`" entry in
  `CommandPaletteViewModel`, and `INavigationAware` / `IConfirmNavigationAway` for page lifecycle
  and unsaved-change guards.
- The working directory is read from `ILocalSettingsService`
  (`WorkingDirectorySettingsKeys.WorkingDirectory`) and kept fresh via
  `IWorkingDirectoryContext.Changed`, the same pattern `StatusBarViewModel` and others use.
- `ExplorerViewModel.NavigateToLocation(LspLocation)` already opens a file as a tab and moves the
  caret to a line. `ExplorerViewModel.OnNavigatedTo` accepts only a `string` file path as its
  navigation parameter today.
- `IDialogService` has only `ConfirmAsync` / `InfoAsync`; there is no text-input dialog contract.
  `IFilePickerService.PickFilesAsync()` takes no file-type filter.
- `FileEncodingDetector` detects a file's encoding / BOM and newline style; `GitIgnoreMatcher`
  gives gitignore-aware file enumeration.

## Goals

1. Any Markdown spec in (or outside) the working directory can be opened as a checklist.
2. Lossless round-trip: opening and saving a spec without changes leaves the file byte-identical;
   saving after changes rewrites only the lines that changed.
3. Work is grouped as the spec groups it (Epic / Feature / Story / Task / Subtask / Bug / Chore /
   Milestone), with an alternative grouped-by-kind view.
4. Full editing parity with the Rider plugin: check off, add, add child, rename, retype, delete,
   move, indent / outdent, save, revert, auto-save.
5. Feels native in both front ends: same page in Avalonia and WinUI, same Fluent styling,
   keyboard-driven.
6. Manage an LLM-driven development process from one place: pick any folder, see every spec
   document in it and its subfolders, and read a spec beside the checklist made from it (R8, R9).

## Non-goals (v1)

- Syncing with external trackers (Jira, GitHub Issues, Azure DevOps).
- Formats other than Markdown (`.md`, `.markdown`).
- More than one spec open at once on the page (the file tree in R8 switches between them).
- Editing the document text directly in the document pane (R9); it is read-only.
- Changing heading levels (indent / outdent of headings). Task-list lines can be indented.
- A multi-level undo stack. v1 has Revert (discard pending) and a single-level Undo Save (R6.6).
- Sending an item to the Assistant panel as a prompt ("implement this task"). Natural follow-up
  epic; the item model is designed so it can be added without changes to the engine.
- Live merging with an Explorer tab that has unsaved edits to the same file (see R7.4).

## Spec format (what the parser understands)

Identical to the Rider plugin's §3; IDs kept so the two stay comparable.

### Headings → groups

- **SF-1** ATX headings (`#` … `######`, up to 3 leading spaces) are items. A heading belongs to
  the nearest preceding heading with a lower level.
- **SF-2** A heading may carry a kind prefix: `## Epic: Billing`, `### Feature: Invoices`.
  Recognised prefixes (case-insensitive, optionally bold, separated by `:` or ` - ` / ` – ` /
  ` — `): `Epic`, `Feature`, `Story`, `Task`, `Subtask` / `Sub-task`, `Bug`, `Chore`, `Milestone`.
- **SF-3** A heading without a kind prefix has kind **Section**.
- **SF-4** A heading may carry its own checkbox: `#### [x] Task: Wire up DI`. A heading without a
  checkbox derives its status from its descendants.

### Task-list lines → checkable items

- **SF-5** A GFM task-list line `- [ ] text` / `- [x] text` (bullets `-`, `*`, `+`, or ordered
  `1.` / `1)`; `x` or `X` = done) is a checkable item.
- **SF-6** A task-list line may carry a kind prefix exactly like a heading.
- **SF-7** Without a prefix, a task-list line directly under a heading (or at the document root)
  is a **Task**; one nested under another task-list line is a **Subtask**.
- **SF-8** A task-list line is a child of the nearest preceding task-list line with strictly
  smaller indentation (tabs count to the next multiple of 4).
- **SF-9** Otherwise a task-list line is a child of the heading whose section it is in.

### Everything else

- **SF-13** _(Paarde addition, not in the Rider plugin.)_ A plain bullet or numbered list line
  with content (`- text`, `1. text`; not a rule like `---` or `* * *`) is also a checkable item,
  open by default, with kinds inferred and nested exactly like SF-6..SF-9, so plans written as
  ordinary lists (e.g. speckit `plan.md`) get a checklist. Checking one writes a box into the
  line (`1. Foundation` → `1. [x] Foundation`); unchecking it again restores the original line.
  An unchecked plain item under a parent whose line has a box is written as `[ ]`, so it stays an
  item when the file is re-read. **Exception:** plain bullets nested under a task-list line with
  a box are that task's notes (SF-10), not subtasks - so `- [ ] T1 …` / `  - Done. …` keeps
  working.
- **SF-10** All other lines (prose, tables, plain bullets under a task-list item (SF-13), blank lines, HTML) are opaque and
  preserved exactly. Each is owned by the nearest enclosing item, so deleting or moving an item
  carries its description with it.
- **SF-11** Lines inside fenced code blocks (```` ``` ```` / `~~~`) are never items.
- **SF-12** Line endings (`\n` / `\r\n`), the trailing newline (or its absence) and the file's
  encoding and BOM are preserved.

Paarde's own `specs/*/tasks.md` (`- [x] T1 Add …`) parse as Tasks with nested Subtasks, and
`ROADMAP.md`'s `### EPIC 15 — …` headings parse as Sections (the number stops the prefix match),
so both open usefully without changes.

## Requirements

### R1 — Page and navigation

- **R1.1** A new **Spec ToDo** page is reachable from the navigation pane in both interface modes
  (Editor-focused and Flow/Wizard), in both front ends.
- **R1.2** The command palette gains **Go to Spec ToDo**, plus **Spec ToDo: Save** and
  **Spec ToDo: Reload**, which are disabled when they can't run.
- **R1.3** Leaving the page with pending changes (and auto-save off) asks to Save / Discard /
  Stay, via the existing `IConfirmNavigationAway` mechanism.

### R2 — Choosing the spec

- **R2.1** _(Superseded by R8 for what is listed; the discovery rules below still decide which
  spec opens first.)_ A spec picker lists the Markdown specs discovered in the current working directory,
  gitignore-aware: root-level `SPEC.md`, `ROADMAP.md`, `TODO.md`, `TASKS.md`, `PLAN.md`
  (case-insensitive), every `*.md` under `specs/`, and every `*.md` under `.kiro/specs/`. Entries
  show the path relative to the working directory, sorted with `specs/**/tasks.md` first.
- **R2.2** **Browse…** opens a file picker filtered to `.md` / `.markdown` and opens any file,
  inside or outside the working directory. Browsed files outside the discovered set are added to
  the picker for that working directory.
- **R2.3** The open spec is remembered per working directory and reopened when the page is shown
  again or the app restarts. Changing the working directory switches to that directory's
  remembered spec (or the first discovered one, or the empty state).
- **R2.4** With no working directory or no spec found, the page shows an empty state explaining
  how to pick one.
- **R2.5** **Open in Explorer** opens the spec file as an Explorer tab.

### R3 — Viewing

- **R3.1** Items are shown as a tree mirroring the spec (**Hierarchy** view).
- **R3.2** **Group by Kind** view groups items under Epics, Features, Stories, Tasks, Subtasks,
  Bugs, Chores, Milestones, Sections (empty groups hidden); each item shows its parent path as
  secondary text.
- **R3.3** Each item shows a checkbox, a kind badge, and its title (inline Markdown such as
  `` `code` `` and `**bold**` rendered, as `MarkdownTextBlock` already does). Done items are
  dimmed and struck through. Items with pending changes show a modified marker.
- **R3.4** Items with children show a three-state checkbox (all / some / none done) and a
  `done/total` counter.
- **R3.5** A filter shows **All**, **Open** or **Done** items; groups stay visible when they
  contain a match.
- **R3.6** A search box filters by title and kind name; ancestors of matches stay visible and are
  expanded.
- **R3.7** A header shows `N of M done (P%)` with a progress bar.
- **R3.8** Expand All / Collapse All; expansion state survives reloads and app restarts, keyed by
  the item's path of titles.
- **R3.9** Double-click or `Enter` on an item opens the spec in Explorer at that item's line.

### R4 — Checking off

- **R4.1** Clicking a checkbox or pressing `Space` toggles the item between done and not done.
- **R4.2** Checking / unchecking an item applies the same state to every checkable descendant.
- **R4.3** A heading with its own checkbox (SF-4) toggles that checkbox and its descendants.
- **R4.4** Checking a heading with no checkbox and no checkable descendants gives it one
  (`## Title` → `## [x] Title`), so any heading can be tracked.
- **R4.5** **Mark Done** / **Mark Not Done** in the toolbar and context menu apply to the
  selected item.

### R5 — Editing

- **R5.1** **Add Item** adds a sibling after the selected item with the same structure (heading or
  task-list line), or a top-level item at the end when nothing is selected.
- **R5.2** **Add Child** adds a child under the selected item. Under a heading the user chooses
  sub-heading or task-list line; under a task-list line only task-list lines are allowed.
- **R5.3** **Edit** (`F2`) changes an item's title and kind.
- **R5.4** **Delete** (`Delete`) removes an item, its descendants and its owned text, after
  confirmation.
- **R5.5** **Move Up / Move Down** (`Alt+Up` / `Alt+Down`) reorders an item among siblings of the
  same structure, carrying its subtree.
- **R5.6** **Indent / Outdent** (`Tab` / `Shift+Tab`, task-list items only), with the Rider
  plugin's FR-21a rules: indent makes the item the last child of the task-list sibling directly
  above it (no prose between); outdent makes it the next sibling of its task-list parent, after
  the parent's subtree. The item's lines, its descendants' lines and their owned text are
  re-indented together (leading whitespace normalised to spaces). An item whose kind was inferred
  takes the kind inferred for its new position (Task ↔ Subtask).
- **R5.7** Add / Add Child / Edit use an inline editor panel on the page (title box, kind picker,
  heading-vs-task-list choice where allowed), not a modal dialog. `Enter` commits, `Escape`
  cancels.
- **R5.8** Toolbar and context-menu actions are disabled when they can't apply to the selection
  (e.g. Indent with no eligible sibling).

### R6 — Saving

- **R6.1** All changes are pending until saved; the page header shows `•` and Save / Revert are
  enabled.
- **R6.2** **Save** (`Ctrl+S` on the page) writes pending changes into the file. Only lines of
  changed items are regenerated; everything else is copied verbatim (Goal 2).
- **R6.3** The write preserves encoding, BOM, line endings and trailing newline (SF-12), and is
  atomic (temp file + replace) so a crash can't leave a half-written spec.
- **R6.4** **Auto-save** (toggle, remembered per working directory, default off) saves after
  every change.
- **R6.5** **Revert** discards pending changes and reloads from disk.
- **R6.6** **Undo Save** restores the file's text from before the last save, provided the file
  hasn't changed on disk since. One level only.
- **R6.7** A failed save (read-only file, I/O error, conflict) shows an error `InfoBar` and keeps
  the pending changes.

### R7 — External changes

- **R7.1** The page watches the open spec on disk. When it changes and there are no pending
  changes, the list reloads automatically (debounced ~300 ms), keeping selection and expansion.
- **R7.2** When it changes while there are pending changes, a warning `InfoBar` offers
  **Reload (discard mine)** or **Keep mine**. Saving while the warning is showing asks for
  confirmation before overwriting the external change.
- **R7.3** Before writing, Save re-reads the file and compares it with the text the model was
  parsed from; a mismatch is treated as R7.2 rather than silently overwriting.
- **R7.4** An Explorer tab showing the same file is not reloaded by this epic. If that tab has
  unsaved edits, its own later save will overwrite the Spec ToDo save. Documented, not solved.
- **R7.5** If the spec is deleted or renamed, the page shows that in an `InfoBar` and offers to
  pick another; pending changes are kept until the user leaves.

### R8 — Spec folder and file tree

- **R8.1** The page has a **spec folder**, which defaults to the working directory.
  **Choose Folder…** picks another one; **Use Working Directory** (shown only when a folder was
  chosen) goes back to the default. The chosen folder is remembered per working directory.
- **R8.2** A **Spec files** pane lists every Markdown file (`.md`, `.markdown`) in the spec folder
  and all its subfolders as a tree of folders and files (folders first, then by name). Hidden
  folders other than `.kiro`, build / package folders (`node_modules`, `bin`, `obj`, `packages`,
  `TestResults`, `graphify-out`) and gitignored paths are skipped. Capped at 2,000 files and
  depth 16.
- **R8.3** Selecting a file in the tree opens its checklist (with the R1.3-style
  Save / Discard / Stay prompt if there are pending changes). The open file is selected in the
  tree and its folders are expanded.
- **R8.4** Files opened with **Browse…** from outside the spec folder appear under an
  **Other files** node.
- **R8.5** A filter box narrows the tree to files whose path contains the text, keeping their
  folders expanded. A counter shows `N Markdown files` or `N of M Markdown files`; a refresh
  button re-scans the folder.
- **R8.6** Folder expansion is kept while the page is open. The **Spec files** toggle shows or
  hides the pane (remembered per working directory); the pane is resizable.
- **R8.7** When a folder is chosen, the file that opens is the first by the R2.1 ranking:
  `tasks.md` files, then files under `specs/`, then root `SPEC` / `ROADMAP` / `TODO` / `TASKS` /
  `PLAN.md`, then the rest by path. A folder with no Markdown files shows the R2.4 empty state.

### R9 — Document pane

- **R9.1** A **Document** pane beside the checklist shows the Markdown file the checklist was
  made from, including pending (unsaved) changes.
- **R9.2** **Rendered** mode shows headings, paragraphs, nested bullet / numbered / task-list
  items (with ☐ / ☑), fenced code, quotes, rules, tables and YAML front matter, with inline
  Markdown rendered and links shown as their text. Text is selectable. **Source** mode shows the
  raw text read-only in a monospace font. The mode is remembered per working directory.
- **R9.3** Selecting a checklist item highlights the block holding its line in the rendered
  document and scrolls it into view. After a structural edit (add / delete / move / indent) the
  highlight is off until the file is saved or reloaded, since line numbers are stale.
- **R9.4** The **Document** toggle shows or hides the pane (remembered per working directory);
  the pane is resizable against the checklist.

## Non-functional requirements

- **NFR-1** Parser, serializer and editor live in `Paarde.Core`, have no UI or I/O dependencies,
  and are fully unit-tested.
- **NFR-2** Round-trip invariant: `Serialize(Parse(text)) == text` for any input, including CRLF,
  no trailing newline, tabs, fences, and invalid Markdown.
- **NFR-3** A 5,000-line spec parses in under 100 ms; no regex in the parser can backtrack
  super-linearly on a long line.
- **NFR-4** File I/O and parsing of large files never block the UI thread; watcher callbacks are
  marshalled through `IUiDispatcher`.
- **NFR-5** The view model lives in `Paarde.Presentation` with no UI-framework references (the
  existing guard test enforces this) and is unit-tested with fakes.
- **NFR-6** Light / dark themes and the transparent-backdrop setting work as on other pages;
  every control has a UIA name (WinUI UI tests rely on them).

## Acceptance criteria

- **AC-1** Opening the Rider plugin's §3.4 example shows Epic "Checkout" ▸ Feature "Payment" ▸
  Task "Integrate gateway" ▸ 2 subtasks, Bug "Double charge on retry", and Feature "Receipts"
  (own checkbox, unchecked). Progress reads 2 of 5 done.
- **AC-2** Checking "Production keys" and saving changes exactly one byte in the file.
- **AC-3** Unchecking "Integrate gateway" and saving sets it and both subtasks to `[ ]`.
- **AC-4** Any sequence of rename / retype / add / delete / move / indent / outdent followed by
  Save produces a file that re-parses to the tree the page shows.
- **AC-5** Opening and saving this repo's own `ROADMAP.md` and every `specs/*/tasks.md` with no
  changes leaves them byte-identical.
- **AC-6** Editing the open spec in Explorer and saving there updates the Spec ToDo page within a
  second, without a prompt (no pending changes).
- **AC-10** A speckit `plan.md` with a numbered "Delivery order" list and nested bullets shows
  each step as an open item with its bullets as subtasks; checking a step and saving writes
  `[x]` into that step and its bullets only, and the file re-parses to the same checklist.
- **AC-8** Choosing a folder containing `a/b/plan.md` lists it under `a ▸ b` in the file tree and
  opens its checklist; selecting another file in the tree opens that file's checklist instead.
- **AC-9** With `specs/spec-todo/tasks.md` open, checking an item updates the rendered document
  to `☑` before saving; selecting an item highlights and scrolls to its line.
- **AC-7** `dotnet build Paarde.slnx` and `dotnet test` pass; `Paarde.Windows.slnx` builds and the
  WinUI smoke tests cover the new page in both modes.

## Open questions

1. Page name in the nav pane: **Spec ToDo** (matches the Rider plugin) or **Tasks**? Draft uses
   Spec ToDo.
2. Should R7.4 be solved now (Explorer tabs reload when the file changes on disk and they aren't
   dirty) since Explorer would benefit generally? Draft keeps it out of scope.
3. ~~Discovery patterns in R2.1: anything else worth including (e.g. `docs/**/*spec*.md`)?~~
   Answered by R8: every Markdown file under the spec folder is listed.
4. Should the document pane follow edits the other way (clicking a block selects the checklist
   item)? Not in this iteration.
