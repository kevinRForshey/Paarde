# Implementation tasks — Passenger-style shell

Implements `requirements.md` using `design.md` (proposed Epic 40). Each task ends with the
requirements it covers. Each phase leaves the app building with 0 warnings and with test pass
counts not dropping. The wizard works end to end after every phase.

Prerequisite: usability-improvement T1 (`FlowNames`) is committed first. It's staged on
`Development` as of 2026-12-16.

## Phase A — Presentation model (no UI change yet)

- [x] T1 `ToolWindowSide`, `ToolWindowDescriptor`, `ToolWindowViewModel`, `ToolWindowCatalog` (the
      ten tool windows, strip order and groups) and `ShellShortcuts`, with tests for unique ids and
      gestures. _(R2.2, R2.5, R5.8, R9.1)_
      Done 2026-12-16: `ToolWindowCatalogTests`. The Git and Assistant windows are titled
      "Changes" and "Agent" (ids stay `git`/`assistant`): "Git" is a retired step name
      (`FlowNamingTests`) and "Assistant" a retired page (`StaleWordingTests`). T7's glyph part
      was done here too (subset font, `NavIcons`, WinUI `NavIconResources.xaml`).
- [x] T2 `ShellLayoutSettingsKeys` and `WorkbenchLayoutViewModel`: one open window per side,
      toggle/hide, size clamping, debounced persistence, first-start default (Flow open), and
      one-time migration from `WorkbenchDock.*`. `WorkbenchDockViewModel` routes its build/run
      auto-open through the layout and keeps its properties as forwarders. _(R2.3, R3.2, R3.3,
      R4.3, R4.4, R9.4)_
      Done 2026-12-16: `WorkbenchLayoutViewModelTests`; `WorkbenchDockViewModelTests` now
      check the layout keys and the migration.
- [x] T3 `WorkbenchDocument` / `StepDocument` / `ToolPageDocument` and
      `WorkbenchDocumentsViewModel` (`IWorkbenchDocuments`): step tab pinned first, de-dup,
      closing selects a neighbour. _(R6.1, R6.2)_
      Done 2026-12-16: `WorkbenchDocumentsViewModelTests`. `IWorkbenchDocuments` isn't mapped
      in Avalonia's DI yet: that waits for T9's tab strip, or the Tools menu would open tabs
      nothing shows.
- [x] T4 `IRecentProjects` (moved out of `MainViewModel`), `MainToolbarViewModel` (badge initials,
      FNV-1a colour index, branch, run group, search, settings) and `NavigationHistoryViewModel`.
      _(R1.3, R1.5)_
      Done 2026-12-16: `MainToolbarViewModelTests`, history tests in
      `WorkbenchDocumentsViewModelTests`. History records steps and tabs, not Spec phases yet.
- [x] T5 `FlowShape` and `FlowTreeViewModel` / `FlowTreeNode`: steps from `FlowRailStepViewModel`,
      Spec phases and tasks, Build tasks, Test checks, Save files; coalesced rebuilds that keep
      expansion; blocked rows disabled with the reason. _(R5.1, R5.2)_
      Done 2026-12-16: `FlowTreeViewModelTests`; sources in `FlowTreeSources.cs`.
- [x] T6 `StatusBarViewModel`: breadcrumb segments with commands, transient message, error/warning
      counts, and a token-optimization slot (hidden until usability T19). `FlowGuideViewModel`:
      `StepLabel` becomes "Spec › Tasks"; `OpenToolCommand` goes through `IWorkbenchDocuments`.
      _(R5.5, R7.2–R7.5)_
      Done 2026-12-16: `IFlowStepPage.FlowLocation` (Spec: the selected phase) feeds both the
      label and the breadcrumb; tests in `StatusBarViewModelTests` and `FlowCoordinatorTests`.

## Phase B — Look

- [x] T7 `Styles/Workbench.axaml` with every §6 token for Light and Dark, size resources, and the
      new `NavIcons` glyphs (subset script + `NavIconsTests`). Add `ContrastTests`, then tune the
      colours until AA passes. _(R8.1–R8.6)_
      Done 2026-12-16: `Paarde.Avalonia/Styles/Workbench.axaml` (merged in `App.axaml`).
      `ContrastTests` (Avalonia.Tests) checks 56 pairs; `ThemeResourceTests` gains a check that
      every token resolves in both variants. Tuning and extra tokens are in design §6. Glyphs were
      done with T1.

## Phase C — Avalonia shell

- [x] T8 `ToolWindowFrame` templated control (header, view switcher slot, ⋮, —, Esc to the centre).
      _(R3.1, R3.4)_
      Done 2026-12-16: `Controls/ToolWindowFrame.cs`, themed in `Styles/WorkbenchShell.axaml`; Esc raises
      `EscapePressed`, which `ShellView` sends to the selected centre tab.
- [x] T9 `ShellView` rewritten as the toolbar/strips/centre/status grid; `NavigationView` removed;
      the step tab hosts the existing frame; tools pages open as kept-alive tabs. "← Back to step"
      and Tools ▾ are removed. _(R5.3, R5.6, R5.7, R6.1, R6.2, R9.3)_
      Done 2026-12-16: `Views/Workbench/DocumentHost` keeps each tab's view alive; `NavigationService`
      sends tools pages to `IWorkbenchDocuments` (now mapped in Avalonia's DI). Deviation: Project
      and History open as centre tabs, not side windows. The tab view and the unsaved-edits prompt
      come through `ShellViewModel` (`PageViewType`, `ConfirmCloseUnsavedAsync`), so views don't
      look up services.
- [x] T10 `MainWindow` title-bar integration and `MainToolbar`: drag/maximize, caption insets per
      OS, badge, project and branch menus, Back/Forward, stepper re-styled for the toolbar,
      search, settings, run group, and the three density levels. Include the Wayland fallback
      (design §11). _(R1.1–R1.6, R5.1)_
      Done 2026-12-16: `Views/Workbench/MainToolbar`. On Linux the system title bar stays and the
      toolbar sits under it (design §11). Density also hides step titles (`ShowStepTitles`) below
      Full. The toolbar glyphs need their own size rule, since the toolbar's text size out-ranks
      `TextBlock.glyph`.
- [x] T11 `ToolStrip` (left top/bottom, right) with pills, badges, tooltips and accessible names, plus
      left/right tool window hosting with splitters. _(R2.1–R2.6, R3.2, R3.5)_
      Done 2026-12-16: `Views/Workbench/ToolStrip`; splitter drags write back to
      `WorkbenchLayoutViewModel`, which clamps and saves. Badges come from `ToolWindowBadges`.
- [x] T12 `FlowToolWindow` tree view. _(R5.2)_
      Done 2026-12-16: `Views/Workbench/FlowToolWindow`; the render tests check that it lists
      five steps. The Specs window (`SpecFilesToolWindow`) opens a file through
      `WorkbenchDocumentsViewModel.ShowSpecTaskEditor`.
- [x] T13 `BottomPanel` replacing the Output expander (PTY wiring moves from `ShellView.axaml.cs`),
      available on every step. _(R4.1–R4.5)_
      Done 2026-12-16: `Views/Workbench/BottomPanel` (Build, Run, Problems, Terminal); Clear on
      Build and Run sends a clear-screen sequence to the terminal buffer.
- [x] T14 `StepDocumentView`: breadcrumb, compact 18 px header, frame, action bar with Back/Next;
      `flow-page` left-aligned. _(R5.4, R5.5, R6.4, R6.5)_
      Done 2026-12-16: `Views/Workbench/StepDocumentView`; `flow-page` is left-aligned in `Flow.axaml`.
- [x] T15 `StatusBar` view, shown everywhere. _(R7.1–R7.4)_
      Done 2026-12-16: `Views/Workbench/StatusBar`.
- [x] T16 Register `ShellShortcuts` in the shell, including the new tool-window gestures.
      _(R5.8)_
      Done 2026-12-16: `ShellView.OnAttachedToVisualTree` adds a window `KeyBinding` for every
      `ShellShortcuts.All` entry, tool windows included.

## Phase D — Verification

- [x] T17 `FlowRenderSession` hosts the full `ShellView`. Render 5 steps × Light/Dark, 3 toolbar
      widths and 1024×700, with clipping asserts and `PAARDE_RENDER_SHOTS` output. _(R10.2, R10.4)_
      Done 2026-12-16: `WorkbenchSweep.cs`, run at the end of the flow walk. Every checkpoint checks
      the toolbar and status bar groups, the primary action, and that no grid cells in the centre
      area overlap. That last check found the Spec picker row running into the phase tabs when a
      side window is open, so below `SpecStepView.StackedPickerWidth` (780) the tabs move to a
      second line.
- [ ] T18 Manual walkthrough on a fresh profile (AC-1, AC-2). Compare the shots with `mockup.svg`
      (AC-3). Both solutions: 0 warnings; Core tests against the T0 baseline. _(R10.1, R10.3)_
      Checked 2026-12-16 (Linux): `Paarde.slnx` 0 warnings. Core 945/947; the two failures read
      repo spec files (`enforced-code-review/tasks.md` has no checkboxes,
      `usability-improvement/tasks.md` doesn't round-trip), not this work. Presentation 1031/1032
      (the known `FlowNamingTests` lines), Avalonia 121/121, render 6/6. R10.3 is covered by
      `EveryWorkbenchToken_ResolvesToAVisibleColour`. Comparing with the mockup found three gaps,
      now fixed: the Flow tree had no spec-name row (R5.2.2), the strip badge covered its icon, and
      Help was unreachable once the Tools menu went (now "Help: How Paarde works" in the palette).
      Still open: the walkthrough itself and the WinUI build, both on Windows.
- [x] T19 Retake the README screenshots (`todo-cli` demo folder, no Project-step path shot).
      _(R10.5)_
      Done 2026-12-16: `ReadmeScreenshots` (render tests, opt-in through `PAARDE_README_SHOTS`)
      builds the demo with an approved csv-export spec and a git change, and writes the five PNGs;
      flow.gif is made from them with ffmpeg. README text updated for the strips, bottom panel and
      palette.

## Phase E — Explorer split (can follow later)

- [x] T20 Extract `ExplorerTreeViewModel`; the Project tool window shows the tree.
      _(R2.2, R6.3)_
      Done 2026-12-16: `ExplorerTreeViewModel` (a singleton) holds the folder, tree, selection and
      status. The Explorer page and `Views/Workbench/ProjectToolWindow` share it, and the page keeps
      its own tree pane until T22. A file chosen in the Project window opens in the Explorer tab.
      The tree follows the open project (`IWorkingDirectoryContext`), and its Open folder now opens
      the project for the whole app. Closing the Explorer tab now lets go of the review and the
      result store (`TutorialViewModel.DetachExplorer`): before this, a closed page went on opening
      tabs for new results. The render walk opens the Project window and a file from it. WinUI only
      had its bindings repointed (`ViewModel.Tree.*`).
- [x] T21 `FileDocument`: files open as centre tabs next to the step tab, with Quick Open, Go to
      Symbol and review links routed to it. _(R6.3, R6.4)_
      Done 2026-12-16: `OpenFilesViewModel` (a singleton) holds the open files, and
      `WorkbenchDocumentsViewModel` keeps a `FileDocument` tab for each, with a dirty dot and a
      breadcrumb (project › folders › file) above its editor (`Views/Workbench/FileDocumentView`).
      The Project window, the Explorer tree, Quick Open and Spec ToDo (`OpenToolPage(Explorer, path)`
      now opens the file) and review links (`TutorialViewModel.FileLinkRequested`) all open files
      there. The Explorer page is down to its tree and the Agent panel. Ctrl+Tab switches centre tabs
      by recent use (`ShellView`'s switcher). WinUI still shows the files on its Explorer page,
      through forwarders on `ExplorerViewModel`, until T23. `ExplorerTreeViewModel.ProjectFolder`
      gives the open project before the tree has loaded, so a file opened first from Quick Open
      knows its project. Tests: `FileDocumentTests`; the render walk opens and closes a file tab.
      Follow-up: pin and split right for centre tabs are deferred (the old Explorer tab strip had
      them; `OpenFilesViewModel` keeps the groups for WinUI).
      Follow-up done 2026-12-16: a file tab's context menu pins it (it moves first, after the step
      tab, and shows a pin in place of its close button), splits it right, or moves it back
      (`OpenFileTabViewModel.RequestMoveLeftCommand`). `WorkbenchDocumentsViewModel.SplitDocuments`/
      `SplitSelected` follow `OpenFilesViewModel`'s groups (`.Groups.cs`); `DocumentHost` shows the
      right group only while it has a tab. Tests: `FileDocumentGroupsTests`; the render walk pins and
      splits a file.
- [x] T22 Assistant and (optionally) Structure on the right strip; retire the Explorer page.
      _(R2.2)_
      Done 2026-12-16: the Agent panel was already the right strip's Agent tool window; the
      Avalonia Explorer page (`ExplorerView`) is deleted. Opening "Explorer" with a file opens a
      file tab (T21); without one, `WorkbenchDocumentsViewModel.ToolWindowRequested` asks the shell
      for the Project tool window. "Open in Review" opens the Agent window, and the palette's entry
      is "Go to Project". WinUI has no listener, so it still opens its Explorer page until T23.
      Not carried over from the page (follow-ups): the review following the selected file tab
      (`TutorialViewModel.AttachExplorer`), and a run's new files opening as tabs by themselves.
      Follow-ups done 2026-12-16: `OpenFilesViewModel` (a singleton) now opens a run's files in the
      background and picks the review's file, and `TutorialViewModel.AttachOpenFiles` replaces
      `AttachExplorer`, so both work with no Explorer page. The review ignores a selected tab whose
      change isn't part of the current result.
      Structure on the right strip is left out (optional).

## Follow-up — WinUI (checked on Windows)

- [ ] T23 `Styles/Workbench.xaml` tokens; title bar through `AppWindow.TitleBar`; shell grid without
      `NavigationView`; `TabView` documents; Flow `TreeView`; bottom panel; status bar.
      _(R1–R8 in WinUI)_
- [ ] T24 Update `Paarde.WinUI.UiTests` automation names and run them. _(R10.1)_
