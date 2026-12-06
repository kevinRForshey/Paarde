# Requirements — Specs page, working list, and nav icons

## Status

Draft, 2026-12-04. Proposed as Epic 33 (`ROADMAP.md`). Not started. Builds on Epic 32
(`specs/spec-todo/`), whose engine, file service, discovery, watcher and Markdown document view it
reuses.

**Goal:** three related changes to the navigation pane, in both front ends:

1. Every nav item gets its own **Material Symbols** icon that says what the page does, so no two
   items look alike.
2. A new **Specs** page, placed just above the checklist page, where the user builds a
   **working list**: the spec documents being worked on right now. From it the user can also
   **create** new specs and **edit** existing ones.
3. The **Spec ToDo** page is renamed **ToDo** and opens whatever spec is chosen on the Specs page.
   Choosing a spec on Specs loads it into ToDo automatically.

## Context and current state

Confirmed by direct inspection, 2026-12-04:

- Nav items are declared in `Paarde.Avalonia/Views/ShellView.axaml` and
  `Paarde.WinUI/Views/ShellView.xaml`: **Explorer** (`Folder`), **Spec ToDo** (`List`),
  **Terminal** (`Keyboard`), **History** (`Clock`), plus the built-in **Settings** item.
  Flow/Wizard mode inserts **Home** (`Home`), **Compose** (`Send`) and **Review** (`Document`) at
  the top from each `ShellView` code-behind (`InsertFlowWizardMenuItemsIfNeededAsync`).
- All icons are Fluent `Symbol` values (`SymbolIconSource` in FluentAvalonia, `SymbolIcon` in
  WinUI). No icon font or Material package is referenced today.
- Spec ToDo is already the second item in Editor-focused mode (after Explorer).
- Spec ToDo's R8 (spec folder + **Spec files** tree) and R2.2 (**Browse…**) already let the user
  pick a spec, but only one at a time and with no notion of "what I'm working on". There is no way
  to create a spec, and editing one means opening it in Explorer.
- `SpecTodoViewModel` is a singleton (the command palette injects it). Its per-directory state is
  `SpecTodoWorkspaceState` (`SpecPath`, `ExtraSpecPaths`, `SpecFolder`, `ShowSpecFiles`, …).
- `IDialogService` has only `ConfirmAsync` / `InfoAsync`; Epic 32 used an inline editor panel
  instead of a text-input dialog.
- The code editor is `CodeEditor` (AvaloniaEdit in Avalonia, Monaco in WebView2 in WinUI, ~90 MB
  per instance — see `specs/winui-frontend/design.md` "Code editor").
- The command palette has **Go to Spec ToDo**, **Spec ToDo: Save** and **Spec ToDo: Reload**.
- WinUI UI tests find the page by the nav item name "Spec ToDo" (`specs/spec-todo` T20, T30, T33).

## Goals

1. A user can tell every page apart by its icon alone, with the nav pane collapsed.
2. A user keeps a short, ordered list of the specs they're working on this session,
   sees each one's progress at a glance, and switches the ToDo checklist between them in one click.
3. A user can create a new spec from a template and edit any spec's Markdown without leaving the
   Specs page.
4. Nothing already working in Spec ToDo (checking, editing, saving, external-change handling,
   document pane) regresses.

## Non-goals (v1)

- Changing icons inside pages (toolbars, tree rows, buttons). Only the nav pane changes.
- Multiple specs open at once on the ToDo page. ToDo still shows one spec; the working list
  switches between them.
- Sharing a working list between working directories, machines or users.
- Linking working-list entries to Assistant prompts or run sessions (natural follow-up: "send
  this spec / task to the Assistant").
- A rich WYSIWYG Markdown editor. Editing is plain Markdown with a rendered preview.
- Creating specs from LLM output ("draft a spec for …"). Follow-up epic.

## Requirements

### R1 — Nav order and names

The nav order follows the work: specs first, then the checklist, then implementing it.

- **R1.1** Flow/Wizard mode order: **Home**, **Explorer**, **Specs**, **ToDo**, **Compose**,
  **Review**, **Terminal**, **History**, then **Settings** in the footer. (Review isn't in the
  order you gave. It stays right after Compose because it shows Compose's results.)
- **R1.2** Editor-focused mode has no Home, Compose or Review today, so its order is the same list
  without them: **Explorer**, **Specs**, **ToDo**, **Terminal**, **History**, **Settings**.
- **R1.2a** The Flow/Wizard items are no longer all inserted at the top. Home goes first;
  Compose and Review go right after ToDo.
- **R1.2b** Epic 34 (`specs/spec-driven-flow/`) replaces the Compose and Review nav items with a
  single **Implement** item after ToDo, shown in both modes. Specs and ToDo stay on separate
  tabs.
- **R1.3** **Spec ToDo** is renamed **ToDo** everywhere the user sees it: nav item, page header
  (`ToDo` / `ToDo •`), command palette (**Go to ToDo**, **ToDo: Save**, **ToDo: Reload**),
  resource strings, README. Class and file names (`SpecTodoViewModel`, `SpecTodoView`, …) and
  persisted settings keys are **not** renamed, so existing user state carries over.
- **R1.4** The command palette gains **Go to Specs**, **Specs: New Spec…** and
  **Specs: Add Spec to Working List…**.

### R2 — Nav icons

- **R2.1** Every nav item uses a glyph from Google's **Material Symbols Outlined** font
  (Apache-2.0), bundled with each front end. No two nav items share a glyph.
- **R2.2** Glyphs:

  | Item | Material symbol | Why |
  | --- | --- | --- |
  | Home | `home` | Start page |
  | Compose | `edit_note` | Writing a prompt |
  | Review | `rate_review` | Reviewing the model's answer |
  | Explorer | `folder_open` | Browsing and editing project files |
  | Specs | `description` | Spec documents |
  | ToDo | `checklist` | Checking items off |
  | Terminal | `terminal` | Shell |
  | History | `history` | Past runs |
  | Settings | `settings` | Settings |

- **R2.3** Icons render at the same size and vertical alignment as the current Fluent icons
  (16 px glyph in the 48 px compact pane), follow the theme foreground in light, dark and
  high-contrast, and show the selected-item indicator as today.
- **R2.4** Glyphs are referenced through one shared table of named constants (not raw codepoints
  in XAML), and a test proves every constant exists in the bundled font.
- **R2.5** Supersedes `specs/fluent-design-pass` R3's choice of `Keyboard` for Terminal (the
  `terminal` glyph doesn't collide with the Run buttons' Play icon either).

### R3 — Working list

- **R3.1** The working list is an ordered list of Markdown files that lasts for **one app
  session**. Every launch starts with an empty list. Nothing about the list is saved to settings.
  While the app runs, each working directory has its own list, so switching away and back brings
  it back.
- **R3.2** Exactly one entry is **active** whenever the list is non-empty. The active entry is the
  spec the ToDo page shows.
- **R3.3** Entries can be added from: the Specs page's file tree (R4.3), **Add from File…**
  (file picker filtered to `.md` / `.markdown`, multi-select), and **New Spec…** (R5). Adding a
  file already in the list selects it instead of duplicating it.
- **R3.4** Entries can be removed (the file is not touched), reordered (drag, or
  **Move Up** / **Move Down** with `Alt+Up` / `Alt+Down`), and the whole list cleared (with a
  confirm).
- **R3.5** Each entry shows its file name, its path relative to the working directory (or full
  path if outside it), and its progress as `N of M done` with a progress bar, using the same
  counting as the ToDo header (Epic 32 R3.7). Progress updates when the file changes on disk or ToDo saves it.
- **R3.6** A file that no longer exists shows as **Missing** with **Locate…** (pick its new
  location) and **Remove** actions. A missing entry can't be made active.
- **R3.7** Because the list is per session, ToDo no longer reopens the last spec at startup.
  This replaces Epic 32's R2.3. On launch, ToDo shows the R7.4 empty state until a spec is chosen
  on the Specs page. The ToDo view settings that are saved per working directory still persist:
  filter, view mode, auto-save, collapsed rows and the document pane.
- **R3.8** A footer shows totals across the working list: `N specs · X of Y done (P%)`.

### R4 — Specs page

- **R4.1** Layout, left to right: **Working list** pane, **Spec files** pane (the Epic 32 R8 file
  tree, moved here), and an **Editor** pane (R6). The Spec files and Editor panes can be hidden
  and resized; visibility and widths are remembered per working directory.
- **R4.2** The Spec files pane keeps Epic 32's R8 behaviour (spec folder, **Choose Folder…** /
  **Use Working Directory**, filter, counter, refresh, ranking, skip rules, caps). Files already in
  the working list show a marker.
- **R4.3** In the file tree, **Add to Working List** (context menu, `Insert`, or the row's `+`
  button) adds the file. **Add Folder** on a folder row adds every Markdown file under it, in
  R8.7 ranking order (asks first if that's more than 10 files).
- **R4.4** Selecting a working-list entry makes it **active** (R7) and shows it in the Editor pane.
  Double-click or `Enter` also navigates to the ToDo page.
- **R4.5** Selecting a file in the tree that isn't in the working list shows it in the Editor
  pane only (preview); it doesn't change the active spec.
- **R4.6** With no working directory, the page shows the same empty state as ToDo's R2.4. With an
  empty working list, the Working list pane explains how to add or create a spec.

### R5 — Creating a spec

- **R5.1** **New Spec…** opens an inline panel on the Specs page (same pattern as Epic 32 R5.7)
  with: **Name** (free text, e.g. "Billing export"), **Template**, and **Location** (defaults to
  `<working directory>/specs/<slug>/`, editable, with **Browse…** for a folder).
- **R5.2** Templates:
  - **Spec (requirements, design, tasks)** — `requirements.md`, `design.md`, `tasks.md` in the
    style of this repo's `specs/*/`.
  - **Task list** — one `tasks.md`.
  - **Blank** — one `<slug>.md` with just a title.
  Templates fill in the name and today's date.
- **R5.3** The slug is derived from the name (lower-case, spaces → `-`, unsafe characters
  removed) and shown live. **Create** is disabled when the name is empty or a target file already
  exists; the panel says which one.
- **R5.4** Creating writes the files (UTF-8, no BOM, `\n` line endings unless the working
  directory's `.editorconfig` says otherwise), adds them to the working list, makes `tasks.md`
  (or the only file) active, and opens it in the Editor pane.
- **R5.5** Templates live as embedded resources so they can be changed without code changes.

### R6 — Editing a spec

- **R6.1** The Editor pane shows the selected file in the shared `CodeEditor` with Markdown
  highlighting, a **Preview** toggle that swaps to the Epic 32 `MarkdownDocumentView` (rendered,
  read-only), and **Save** (`Ctrl+S` while the pane has focus), **Revert**, and
  **Open in Explorer**.
- **R6.2** The pane header shows `•` when there are unsaved edits. Leaving the Specs page,
  switching the edited file, or switching working directory with unsaved edits asks
  Save / Discard / Stay, like ToDo's R1.3.
- **R6.3** Saving goes through `ISpecFileService`: encoding, BOM, line endings and trailing newline
  are preserved and the write is conflict-checked (Epic 32 R6.3, R7.3). A conflict shows an
  `InfoBar` offering **Reload** (discard my edits) or **Overwrite**.
- **R6.4** When the open file changes on disk and there are no unsaved edits, the pane reloads
  silently. With unsaved edits, an `InfoBar` offers **Reload** / **Keep mine**.
- **R6.5** If ToDo has pending (unsaved) changes to the same file, the Editor pane is read-only
  and an `InfoBar` says so, with **Save ToDo changes** and **Discard ToDo changes** actions. This
  keeps one writer per file at a time.
- **R6.6** Saving in the Editor pane makes the ToDo page (if it shows that file) reload through its
  existing watcher path (Epic 32 R7.1), with no prompt.

### R7 — Active spec → ToDo

- **R7.1** Making an entry active loads that file into the ToDo page immediately, whether or not
  ToDo is the current page. The Specs page is the only way to choose what ToDo shows. ToDo's
  drop-down (R7.3) is a shortcut to the same working list and doesn't hold a separate selection.
- **R7.2** If ToDo has pending changes to its current file: with auto-save on, they're saved
  first; otherwise the user is asked Save / Discard / Cancel. **Cancel** leaves the previous entry
  active and selected.
- **R7.3** The ToDo page's **Spec files** pane (Epic 32 R8) and **Browse…** are removed. In their
  place, a **working-list switcher** (a drop-down of working-list entries with progress) sits at
  the top of the page; choosing one there makes it active, exactly as on the Specs page. An
  **Edit on Specs page** button navigates to Specs with that file in the Editor pane.
- **R7.4** With an empty working list, ToDo shows an empty state: "No specs in your working list"
  with **Go to Specs** and **New Spec…** buttons.
- **R7.5** ToDo's document pane (Epic 32 R9), view modes, filter, search, editing, saving and
  external-change handling are unchanged.

## Non-functional requirements

- **NFR-1** New view models live in `Paarde.Presentation` with no UI-framework references (guard
  test) and are unit-tested with fakes.
- **NFR-2** Progress for every working-list entry is computed off the UI thread; a 20-entry list
  of 5,000-line specs refreshes in under 500 ms. Recomputation is debounced (300 ms) and cached
  by file length + last-write time.
- **NFR-3** The bundled icon font adds under 100 KB per front end (subset to the glyphs used plus
  a reserve list — see design).
- **NFR-4** Every new control has a UIA name; WinUI UI tests use them.
- **NFR-5** Light / dark / high-contrast and the transparent-backdrop setting work as on other
  pages.

## Acceptance criteria

- **AC-1** With the nav pane collapsed, every nav item shows its own Material glyph (R2.2) in
  both front ends and both themes, and the order matches R1.1 in Flow/Wizard mode and R1.2 in
  Editor-focused mode.
- **AC-2** Adding `specs/spec-todo/tasks.md` and `specs/spec-working-set/tasks.md` to the working
  list, selecting the second, and navigating to ToDo shows the second's checklist; switching via
  ToDo's drop-down shows the first.
- **AC-3** Switching to another working directory shows that directory's list, which is empty
  at first. Switching back shows the first list unchanged. After a restart, both lists are empty
  and ToDo shows its empty state.
- **AC-4** **New Spec…** with name "Billing export" and the Spec template creates
  `specs/billing-export/{requirements,design,tasks}.md`, adds all three, makes `tasks.md` active,
  and ToDo shows its checklist.
- **AC-5** Editing `tasks.md` in the Editor pane (ticking a box by hand) and saving updates ToDo's
  checklist and the entry's progress within a second.
- **AC-6** With an unsaved check in ToDo, selecting another working-list entry asks
  Save / Discard / Cancel; Cancel keeps the original active; Save writes exactly that change.
- **AC-7** A user who had a spec open in Epic 32's Spec ToDo starts the app and sees ToDo's empty
  state (R3.7, R7.4). After choosing a spec on Specs, that spec's saved collapsed rows and the
  saved filter come back.
- **AC-8** `dotnet build Paarde.slnx` and `dotnet test` pass; `Paarde.Windows.slnx` builds, and
  the WinUI smoke tests cover Specs and ToDo in both modes.

## Decisions (2026-12-04)

1. **Order:** Home, Explorer, Specs, ToDo, Compose, Terminal, History, Settings (R1). Review stays
   after Compose.
2. **Name:** **ToDo** for the checklist page and **Specs** for the new page.
3. **Session:** a working list lasts from app launch to exit and is never saved (R3.1, R3.7).
4. **ToDo's file tree** moves to the Specs page. ToDo always shows the spec chosen on Specs
   (R7.1, R7.3).

## Follow-up

The next epic joins these pages into one flow: create a spec, turn it into a ToDo list, implement
the ToDo items through Compose / Review, and tick them off as the work lands. The R1 nav order
already matches that flow. The working list and active spec (`ISpecWorkingSet`) are the state
that flow will build on.
