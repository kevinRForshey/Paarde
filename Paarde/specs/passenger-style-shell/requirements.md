# Requirements — Passenger-style shell

## Status

Draft, 2026-12-16 (proposed Epic 40). Not yet reviewed or approved. Builds on Epic 36
(`specs/sdd-workflow/`), Epic 38 (`specs/clean-flow-ui/`) and `specs/ease-of-use/`. Changes where
several `specs/usability-improvement/` tasks put their UI; see design.md §9.

**Goal:** give Paarde the layout and feel of a modern desktop IDE, modelled on the open-source
Passenger IDE (github.com/Zaneris/passenger, itself in the style of JetBrains' "New UI"). The
guided Spec-Driven Development wizard (Project → Spec → Build → Test → Save) must stay the way
work moves forward.

Decided by the user on 2026-12-16:
- **Where the wizard lives:** a stepper in the main toolbar, plus a **Flow** tool window (the first
  icon on the left strip) listing steps, Spec phases and tasks. The current step's page fills the
  centre like an editor tab, with Back/Next in a slim bar at its bottom.
- **Themes:** one look, dark and light, following the existing theme setting. No theme picker.
- **Order of work:** finish usability-improvement T1. Build this shell, then re-point
  usability-improvement T3–T5, T19 and T23 at the new surfaces instead of the old ones.
- **Process:** this spec first; the user reviews it before any code changes.

## Context

Passenger's window (screenshots `site/images/*-dark.webp` in its repo, read 2026-12-16):

- A **coloured main toolbar** that is also the title bar. It holds a project badge (initials on a
  coloured square), the project name with a switcher, the Git branch with a switcher, Back/Forward,
  the run configuration with Run, Debug, Profile and Stop, Search and Settings.
- **Thin icon strips** down both window edges, one icon per tool window, with the active one drawn
  as a filled pill and groups split by a short divider.
- **Tool windows** (Explorer, Live Visual Tree, Properties, and so on) dock left, right or bottom.
  Each has a header: a bold title, an optional view switcher, a ⋮ options button and a — minimize
  button.
- An **editor area** of tabs in the centre, with a breadcrumb under the tabs.
- A **bottom panel** of tabs (Terminal, Agent, …) with a + button.
- A **status bar**: a breadcrumb on the left, a transient run message, then branch, changed-line
  count, problem counts, caret position, line endings, encoding, indentation and language.
- **Dense, quiet chrome:** neutral panels, one accent colour, a selected row drawn as a tinted bar
  with an accent edge, and 13–14 px UI text.

Paarde today (Avalonia `Views/ShellView.axaml`, WinUI `Views/ShellView.xaml`):

- A FluentAvalonia `NavigationView`. Its pane is hidden on flow pages and shown on tools pages.
- A step rail across the top with the project name and a **Tools ▾** menu.
- A large page header ("Step 2 of 5 · Spec", a 24 px headline, help text, "Why this step?").
- Back/Next at the bottom of the window.
- On tools pages and the Test step only: a Build/Run toolbar and an **Output** expander (Build, Run,
  Problems, Terminal).
- A status bar, shown on tools pages only.
- Tools (Explorer, Task editor, Terminal, History, Settings) **replace** the step page, and a
  "← Back to <step>" button returns to it.
- The page content sits in a centred column up to `FlowColumnWidth` wide, leaving wide empty
  margins.
- Hosting the whole shell headlessly hangs inside `NavigationView.AnimateSelectionChanged`, so the
  render tests can only render single pages.

## Requirements

### R1 — Main toolbar

- **R1.1** The window's top band is one main toolbar that also acts as the title bar. It can be
  dragged to move the window, double-clicked to maximize, and it keeps the platform's
  minimize/maximize/close buttons (or macOS traffic lights) in their usual place.
- **R1.2** The toolbar's background is the theme's toolbar colour (R8.2), distinct from the panels
  below it, in both light and dark.
- **R1.3** From the left, the toolbar shows:
  - **R1.3.1** A project badge: up to two initials of the project folder name on a rounded square.
    The badge's colour is picked from a fixed palette by a stable hash of the folder path, so the
    same project always gets the same colour.
  - **R1.3.2** The project name with a ▾. Clicking opens a menu with recent projects, Open folder…
    and the project path (copyable). It shows "No project" when none is open.
  - **R1.3.3** The current Git branch with a ▾, hidden when the folder isn't a Git repository.
    Clicking opens the Git tool window.
  - **R1.3.4** Back and Forward buttons that move through the places the user has been (flow
    steps, Spec phases, opened tool pages and files). Each is disabled when there's nowhere to go.
- **R1.4** The toolbar's centre shows the **flow stepper** (R5.1).
- **R1.5** From the right, the toolbar shows Settings (gear), Search (opens the command palette
  with Quick Open's results included), and a run group: the run configuration picker, then Build,
  Run and Stop as icon buttons with tooltips. Stop is enabled only while something runs.
- **R1.6** When the window is too narrow, the toolbar gives up space in this order: step titles
  collapse to numbered markers (tooltips keep the names), the branch name shortens with an
  ellipsis, then the run configuration name shortens. The badge, stepper markers, Run and Search
  stay visible down to the minimum window width (R10.4).

### R2 — Tool window strips

- **R2.1** A thin icon strip runs down the left and right edges of the window, between the toolbar
  and the status bar.
- **R2.2** Each icon opens one tool window. The left strip's top group holds Flow, Project
  (Explorer), Spec files and Git. Its bottom group holds Terminal, Build output, Run output and
  Problems, which open in the bottom panel (R4). The right strip holds Assistant and History.
- **R2.3** Clicking an icon opens its tool window. Clicking it again, or the window's — button,
  hides it. Only one tool window per side (left, right, bottom) is open at a time; opening another
  on the same side replaces it.
- **R2.4** The icon of an open tool window is drawn on a filled accent pill. The other icons are
  plain. Hover shows a tooltip with the tool window's name and its keyboard shortcut.
- **R2.5** An icon can carry a small badge: Problems shows the error count, Git the number of
  changed files, and Run a dot while a program runs. The badge's meaning is also in the tooltip,
  not given by colour alone.
- **R2.6** Every strip icon is keyboard-focusable and has an accessible name.

### R3 — Tool windows

- **R3.1** Every tool window has the same header: a bold title, an optional view switcher (for
  example Spec files: *Current spec* / *All specs*), a ⋮ options menu and a — hide button.
- **R3.2** The edge between a tool window and the centre can be dragged to resize it. Sizes have
  sensible minimums and maximums and are remembered per tool window across restarts.
- **R3.3** Which tool window is open on each side is remembered across restarts. On a first start
  the Flow tool window is open and the others are closed.
- **R3.4** Esc in a tool window moves focus back to the centre without closing it.
- **R3.5** Opening or closing a tool window never changes the flow step, the page shown in the
  centre or anything typed in it.

### R4 — Bottom panel

- **R4.1** The bottom panel replaces the Output expander. It has tabs for Terminal, Build, Run and
  Problems, a — hide button, and a ⋮ menu with Clear.
- **R4.2** The bottom panel can be opened on any step and on any tab, not only on the Test step and
  tools pages. It starts hidden.
- **R4.3** Starting a build or run opens the bottom panel on the matching tab, as the Output
  expander does today.
- **R4.4** The panel's height is draggable and remembered. The open tab and whether the panel is
  open are remembered, and existing `WorkbenchDock.*` settings carry over.
- **R4.5** There is one terminal session, shared with everything that showed it before.

### R5 — The wizard in the new shell

- **R5.1** The toolbar stepper shows the five steps with their markers and states (done, current,
  not started, waiting, blocked) and Spec's phase progress, from the same data as today's rail
  (`FlowRailViewModel`). Clicking a step goes there, following the same gates. A blocked step's
  tooltip gives the reason. The "↩ Round 2" loop indicator sits next to the stepper.
- **R5.2** The **Flow** tool window shows the flow as a tree:
  - **R5.2.1** One row per step, with its state shape and title. The current step is selected.
  - **R5.2.2** Under Spec: the active spec's name, then its phases (Requirements, Design, Tasks)
    with approved / open / not started state. Skipped phases aren't listed.
  - **R5.2.3** Under Tasks: each task with its id, title and done state, read from the tasks
    document. Ticking happens on the Spec page, not here.
  - **R5.2.4** Under Build: the tasks the next agent run will build. Under Test: the checks and
    their last result. Under Save: the files waiting to be committed.
  - **R5.2.5** Activating a row goes to that step (and phase), with the same gates as the stepper.
    A blocked row says why in its tooltip and does nothing.
- **R5.3** The current step's page fills the centre as its first tab (R6.1).
- **R5.4** Back/Next sit in a slim action bar at the bottom of the step tab, not at the window's
  bottom. They keep today's labels, primary styling, pulse, enablement, tooltips and Ctrl+Enter /
  Ctrl+Alt+Left shortcuts.
- **R5.5** The step page's header is compact: a breadcrumb-style label ("Spec › Tasks"), then the
  headline at 18 px, then the help line and "Why this step?". It's left-aligned with the page
  content.
- **R5.6** Opening a tool window, a tools page or a file never leaves the flow. The step tab stays
  in place, and selecting it returns to the step exactly as it was. The "← Back to <step>" button
  and the Tools ▾ menu are removed. Everything they reached is in the strips, the toolbar or a tab.
- **R5.7** There is still exactly one shell and no mode switch (Epic 36 decision).
- **R5.8** The Alt+1…Alt+5 step shortcuts and the Back/Next shortcuts still work. No new shortcut
  takes a key combination that already has a binding.

### R6 — Centre tabs

- **R6.1** The centre is a tab strip over a content area. The first tab is the current step, titled
  by its name (and phase on Spec, for example "Spec · Tasks"). It has a step icon and can't be
  closed or moved.
- **R6.2** Tools pages that aren't tool windows (Settings, the full Task editor, Help) open as
  closable tabs to the right of the step tab. Opening one that is already open selects it.
- **R6.3** Files opened from the Project tool window, Quick Open, a review or Go to Symbol open as
  closable file tabs, with a dot for unsaved changes and the editor's existing behaviour.
- **R6.4** Under the tabs, a breadcrumb shows where the open tab is (folder › file, or
  Project › Spec › phase).
- **R6.5** The step page's content uses the centre's width. The page's main card stretches up to a
  readable maximum width and is left-aligned with the header, instead of centred with empty
  margins.

### R7 — Status bar

- **R7.1** The status bar is shown everywhere, flow pages included.
- **R7.2** Left: a breadcrumb of the current place (project › step › phase, or project › folder ›
  file). Each segment can be clicked to go there.
- **R7.3** Middle: the latest transient message, such as "Agent running · 1m 12s" or "Build
  succeeded". It clears or ages out as today's InfoBars do.
- **R7.4** Right: the Git branch, the count of changed files (pencil icon), error and warning counts
  (opens Problems), the language server state, and the run configuration. While a file tab has
  focus, also the caret's line:column. Each item opens the matching tool window when clicked.
- **R7.5** The status bar has a slot for usability-improvement R5.10's token optimization
  indicator.

### R8 — Look

- **R8.1** One look with a dark and a light variant. It follows the existing theme setting (System,
  Light, Dark).
- **R8.2** Every chrome colour is a named token in one resource dictionary per front end, defined
  for both variants: toolbar background and foreground, strip background, active pill, panel
  background, centre background, tab (normal, hover, selected), selected row (tint plus accent
  edge), separators, status bar, badge. No view hard-codes a chrome colour.
- **R8.3** The accent colour is the one Paarde already uses for primary buttons. It is reused for
  the pill, the selected row edge, the selected tab underline and the current step marker.
- **R8.4** Chrome is dense: about 40 px toolbar, 28 px tree and list rows, 26 px status bar,
  13 px UI text and 12 px status bar text. Page body text stays readable (14 px).
- **R8.5** Text contrast is at least WCAG AA (4.5:1 normal text, 3:1 large text and icons) in both
  variants, including text on the toolbar colour.
- **R8.6** Icons are the Material Symbols already bundled, extended as needed through
  `tools/icons/subset-material-symbols.sh`.
- **R8.7** Nothing is copied from Passenger: no name, logo, icons, artwork or theme files. Only the
  layout conventions it shares with other IDEs are reused.

### R9 — Architecture

- **R9.1** The tool window registry, which tool window is open on each side, sizes, the centre's
  tabs, the toolbar's state, the Flow tree, navigation history and the status bar's items are view
  models in `Paarde.Presentation`. The front ends only lay them out.
- **R9.2** `Paarde.Presentation` still references no UI packages
  (`PresentationAssemblyReferenceTests`).
- **R9.3** The Avalonia shell no longer uses `NavigationView`. The step's page is hosted by the step
  tab, and tools pages by their own tabs.
- **R9.4** Layout settings are stored through `ILocalSettingsService` under one key prefix, shared by
  both front ends like every other setting.

### R10 — Quality

- **R10.1** Both solutions build with 0 warnings, and test pass counts don't drop (Core against the
  baseline).
- **R10.2** The Avalonia render tests render the **whole** shell headlessly, in light and dark, on
  each of the five steps, with the Flow tool window and the bottom panel open, and save
  screenshots under `PAARDE_RENDER_SHOTS`.
- **R10.3** `ThemeResourceTests` cover every new token in both variants.
- **R10.4** The window still works at 1024×700: nothing overlaps, and the step page's primary
  action stays visible.
- **R10.5** The README's screenshots are retaken from the new shell. They must not show a path that
  contains the username.

## Out of scope

- Several named looks, or a theme picker beyond System/Light/Dark.
- Tearing tabs or tool windows off into separate windows, split editor groups beyond what Explorer
  already has, and dragging tool windows between sides.
- Passenger features that aren't layout: debugger, profiler, DB tools, designers, MCP server.
- Changing what any flow step does, its gates or its wording (except R5.5's header layout).

## Acceptance

- **AC-1** On a fresh profile, Paarde opens with the toolbar, both strips, the Flow tool window,
  the Project step in the centre and the status bar. A new user can go Project → Spec → Build →
  Test → Save using only the step tab's Next button, as today.
- **AC-2** On any step, opening Project, Git, Terminal or Settings and then clicking the step tab
  (or the Flow tool window's current row) shows the step unchanged, with nothing typed lost.
- **AC-3** The render-test screenshots of all five steps, light and dark, look like an IDE in the
  Passenger/JetBrains style and match `mockup.svg` in layout.
