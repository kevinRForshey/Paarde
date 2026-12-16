# Design — Passenger-style shell

Implements `requirements.md`. The layout is drawn in `mockup.svg` (dark variant; light swaps the
tokens in §6).

```
┌──────────────────────────────────── main toolbar (R1) ────────────────────────────────────┐
│ [TC] todo-cli ▾  ⎇ main ▾  ← →    ✓Project ─ ②Spec Tasks 2/5 ─ 3 Build ─ 4 Test ─ 5 Save   ⚙ ⌕ │ cfg ▾ ⚒ ▶ ■ │
├──┬──────────────────┬──────────────────────────────────────────────────────────────────┬──┤
│▣ │ Flow        ⋮ —  │ [◆ Spec · Tasks] [Settings ×] [Program.cs ×]                     │✦ │
│📁│ ✓ Project        │ todo-cli › Spec › Tasks                                          │⟲ │
│▤ │ ● Spec           │ Spec › Tasks                                                     │  │
│⎇ │   csv-export     │ Ready to build csv-export.                                       │  │
│  │   ✓ Requirements │ 3 tasks are left to build.  Why this step?                       │  │
│  │   ✓ Design       │ ┌──────────────── page card (left-aligned, R6.5) ───────────┐    │  │
│  │   ● Tasks  2/5   │ │ …                                                         │    │  │
│  │     ☑ T1 …       │ └───────────────────────────────────────────────────────────┘    │  │
│  │ ○ Build          │──────────────────────────────────────────── step action bar (R5.4)│  │
│  │ ○ Test           │ ← Project                                      [ Build 3 tasks → ]│  │
│──│ ○ Save           ├──────────────────────────────────────────────────────────────────┤  │
│⌨ │                  │ Terminal  Build  Run  Problems                             ⋮ —   │  │
│⚠ │                  │ $ …                                                              │  │
├──┴──────────────────┴──────────────────────────────────────────────────────────────────┴──┤
│ todo-cli › Spec › Tasks        Agent running · 1m 12s     ⎇ main  ✎ 3  ⓧ 0 ⚠ 2  LSP ok  cfg │
└────────────────────────────────────────── status bar (R7) ─────────────────────────────────┘
```

## 1. Presentation: the workbench model (R9.1)

New folder `Paarde.Presentation/ViewModels/Workbench/`. Everything is a DI singleton, registered in
`AddPaardePresentation()`.

### 1.1 Tool windows

```csharp
public enum ToolWindowSide { Left, Right, Bottom }

public sealed record ToolWindowDescriptor(
    string Id,                 // "flow", "project", "specs", "git", "terminal", "build", "run",
                               // "problems", "assistant", "history"
    string Title,
    string Glyph,              // NavIcons constant
    ToolWindowSide Side,
    StripGroup Group,          // Top | Bottom (where the icon sits on its strip)
    string? Shortcut,          // display text, e.g. "Alt+F12"
    Type ContentViewModel);    // resolved from DI; the front end maps it to a view

public sealed partial class ToolWindowViewModel : ObservableObject
{
    public ToolWindowDescriptor Descriptor { get; }
    [ObservableProperty] bool isOpen;
    [ObservableProperty] string? badgeText;     // "2", "•", null (R2.5)
    [ObservableProperty] string badgeDescription; // goes in the tooltip
    public string ToolTip { get; }              // "Problems (Alt+6) · 2 errors"
    public IRelayCommand ToggleCommand { get; }
    public object Content { get; }              // the content view model, lazily resolved
}
```

`ToolWindowCatalog` (static) lists the ten descriptors in strip order. That is the single place that
decides what is on which strip (R2.2).

**Shortcuts (R5.8).** Alt+1…5 already belong to the steps, so JetBrains' Alt+1 for Project can't be
used. Today the shell's gestures are scattered through `ShellView.axaml.cs`: Ctrl+P, Ctrl+Shift+P,
Ctrl+Shift+O, Ctrl+Alt+Left/Right, Ctrl+Enter, Alt+1…5, and Ctrl+Shift+F12 for DevTools. A new
`ShellShortcuts` list in Presentation records each gesture with its command id, and the front ends
register from it. Tool windows get Alt+0 Flow, Alt+6 Project, Alt+7 Spec files, Alt+8 Git,
Alt+9 Problems and Alt+F12 Terminal. The others are reachable from the strip and the palette only.
The SpecTodo editor's local gestures (Alt+Up/Down, F2, …) are scoped to that view and don't clash.

**Content view models are the existing ones, reused.** Project = `ExplorerViewModel`'s tree part
(§5, phase E). Until then, the Project icon opens the Explorer *page* as a centre tab. Specs =
`SpecTodoFilesViewModel`. Git = `GitViewModel`. Terminal/Build/Run/Problems = the
`WorkbenchDockViewModel` parts they already bind to. History = `HistoryViewModel`. Assistant =
`AssistantPanelViewModel`. Flow = the new `FlowTreeViewModel` (§3).

### 1.2 Layout

```csharp
public sealed partial class WorkbenchLayoutViewModel : ObservableObject
{
    public IReadOnlyList<ToolWindowViewModel> LeftTop, LeftBottom, Right; // strip contents
    [ObservableProperty] ToolWindowViewModel? left;    // open on each side, or null (R2.3)
    [ObservableProperty] ToolWindowViewModel? right;
    [ObservableProperty] ToolWindowViewModel? bottom;
    [ObservableProperty] double leftWidth;             // clamped 180–600
    [ObservableProperty] double rightWidth;            // clamped 220–700
    [ObservableProperty] double bottomHeight;          // clamped 120–60% of window
    public void Open(string id); public void Toggle(string id); public void Hide(ToolWindowSide side);
}
```

- One open window per side is enforced here, not in the views (R2.3).
- Persisted through `ShellLayoutSettingsKeys` (`Layout.Shell.Left`, `.Right`, `.Bottom`,
  `.LeftWidth`, …). Writes are debounced 300 ms so dragging a splitter doesn't write on every pixel
  (R3.2, R3.3, R9.4).
- **First start:** `Left = flow`, others null (R3.3).
- **Migration (R4.4):** if `Layout.Shell.Bottom` is unset, read `WorkbenchDock.ActiveTab` and
  `WorkbenchDock.IsExpanded` once and map `"Build"|"Run"|"Problems"|"Terminal"` to the bottom
  ids. `WorkbenchDockViewModel` keeps its PTY wiring and its auto-open on build/run, but routes that
  through `layout.Open("build" | "run")` (R4.3). Its own `IsExpanded`/`ActiveTabKey` become
  forwarding properties over `Bottom`, so existing tests keep their meaning.

### 1.3 Centre documents (R6)

```csharp
public abstract partial class WorkbenchDocument : ObservableObject
{
    public abstract string Id { get; }
    [ObservableProperty] string title; [ObservableProperty] string glyph;
    public virtual bool CanClose => true;
    [ObservableProperty] bool isDirty;
}
public sealed class StepDocument : WorkbenchDocument  { /* CanClose false; title from coordinator */ }
public sealed class ToolPageDocument : WorkbenchDocument { public Type PageViewModel; }
public sealed class FileDocument : WorkbenchDocument  { public OpenFileTabViewModel Tab; } // phase E

public sealed partial class WorkbenchDocumentsViewModel : ObservableObject   // IWorkbenchDocuments
{
    public ObservableCollection<WorkbenchDocument> Documents;  // [0] is always the StepDocument
    [ObservableProperty] WorkbenchDocument selected;
    public void OpenToolPage(Type pageViewModel);  // select if already open (R6.2)
    public void SelectStep();
    public IRelayCommand<WorkbenchDocument> CloseCommand;
}
```

**How navigation changes.** Today one `Frame` shows either a flow page or a tools page, and
`FlowCoordinator.SetActivePage` decides "in flow / not in flow" from whatever is shown. In the new
shell:

- The step tab owns the existing `IFrameNavigationService` frame. Flow pages still navigate in it
  exactly as now, so `FlowCoordinator`, `FlowPageAdapters` and every page's `OnNavigatedTo` are
  untouched.
- Tools pages are no longer navigated *to*. `FlowGuideViewModel.OpenToolCommand` (and the palette
  entries that called it) calls `IWorkbenchDocuments.OpenToolPage(type)` instead. The front end
  creates the page view once per open tab through the existing `IPageService` lookup.
- `FlowCoordinator.ActivePage` is therefore always the step tab's page, so `IsNotInFlow` is always
  false. `ShowBackToFlow`, `BackToFlowLabel` and `ShowRunTools` go away (R5.6). The Test step's
  inline Build/Run toolbar is replaced by the toolbar's run group (R1.5), available everywhere.
- **Restoring state (R3.5, R5.6, AC-2):** switching tabs only changes which content is visible.
  Both front ends keep every open tab's view alive (a `Carousel`/`ContentControl` per document, not
  re-created on selection), so nothing typed is lost.

### 1.4 Navigation history (R1.3.4)

`NavigationHistoryViewModel` records a `NavLocation(kind, key)` whenever the step, the Spec phase or
the selected document changes. It doesn't record when the change came *from* Back/Forward, and it
collapses repeats. It holds Back/Forward commands with `CanExecute`, and caps history at 50 entries.
Going back to a step uses `IFlowCoordinator.GoTo`, so the gates apply. A location that is no longer
reachable (a closed tab, a blocked step) is skipped.

## 2. Main toolbar (R1)

`MainToolbarViewModel`:

| Member | Source |
|---|---|
| `ProjectName`, `ProjectPath` | `IWorkingDirectoryContext` (as `FlowRailViewModel.ContextText` does today) |
| `BadgeInitials` | First letters of up to two words of the folder name, split on `-_. ` and camelCase ("todo-cli" → "TC", "Paarde" → "PA"); "?" when there's no project |
| `BadgeColorIndex` | `(int)(Fnv1a32(normalizedPath) % 8)`. The front end maps the index to one of 8 `ProjectBadgeN` tokens (§6). FNV-1a is used, not `string.GetHashCode`, because it must be the same on every run (R1.3.1) |
| `RecentProjects`, `OpenFolderCommand` | `MainViewModel.RecentProjects` (max 6) and its folder picker, moved behind a small `IRecentProjects` service so the toolbar and the Project step share one list |
| `BranchName`, `HasBranch` | `StatusBarViewModel.GitBranchName` |
| `Steps`, `LoopText` | the existing `FlowRailViewModel`, **reused as-is** (R5.1) |
| `RunPanel` | the existing `RunPanelViewModel` (configs, Build/Run/Stop) |
| `SearchCommand` | opens `CommandPaletteViewModel` with Quick Open attached (already wired) |
| `SettingsCommand` | `documents.OpenToolPage(typeof(SettingsViewModel))` |
| `Back`, `Forward` | `NavigationHistoryViewModel` |

The narrowing order (R1.6) is a view concern, driven by one `ToolbarDensity` value (Full / Compact
/ Minimal) that the view computes from its width with fixed breakpoints. It's tested with render
tests at three widths.

## 3. Flow tool window (R5.2)

`FlowTreeViewModel` builds an `ObservableCollection<FlowTreeNode>`:

```csharp
public sealed partial class FlowTreeNode : ObservableObject
{
    public FlowTreeNodeKind Kind;        // Step, Spec, Phase, Task, Check, File
    [ObservableProperty] string title; [ObservableProperty] string? detail;   // "2/5", "R1.3"
    [ObservableProperty] FlowShape shape;    // Done, Current, NotStarted, Waiting, Blocked,
                                            // Approved, Open, Checked, Unchecked, Passed, Failed
    [ObservableProperty] string toolTip; [ObservableProperty] bool isExpanded, isSelected, isEnabled;
    public ObservableCollection<FlowTreeNode> Children;
    public IRelayCommand ActivateCommand;   // GoTo(step) / Spec SelectPhase; disabled if blocked
}
```

- Step nodes come from `FlowRailStepViewModel`, sharing its `State`, `ToolTip` and blocked reason, so
  the stepper and the tree can't disagree (R5.1, R5.2.1).
- Spec children come from `SpecWorkspaceViewModel.VisiblePhases` and `TasksDocument` (R5.2.2,
  R5.2.3). Build children come from `BuildStepViewModel`'s pending tasks, Test children from
  `TestViewModel`'s `CheckRowViewModel`s, and Save children from `GitViewModel`'s changed files
  (R5.2.4). These view models are singletons/long-lived today, so the tree subscribes to their change
  events. Children of steps that aren't reached yet are empty.
- **Updates are coalesced:** `coordinator.StateChanged` and the child sources mark the tree dirty,
  and one rebuild runs on the next UI dispatcher tick through `IUiDispatcher`. Rebuilds keep
  `IsExpanded` by node key, so the tree doesn't flicker or collapse.
- `FlowShape` replaces the ad-hoc `Marker` strings in the tree only. The stepper keeps `Marker` for
  now. usability-improvement T4 introduces `ShapeKind` and should reuse `FlowShape` (§9).

## 4. Step tab content (R5.3–R5.5, R6.5)

The step tab hosts, top to bottom: the breadcrumb row (R6.4), the compact header (R5.5), the
frame, and the action bar (R5.4). `FlowGuideViewModel` keeps `StepLabel`, `Headline`, `HelpText` and
`WhyText`. Only `StepLabel`'s format changes, to "Spec › Tasks" (phase from `SpecProgress`'s
source). `FlowFooterViewModel` is unchanged and just moves inside the step tab.

`Styles/Flow.axaml`: `FlowColumnWidth` stays as the card's `MaxWidth`, but `flow-page` aligns left
with 24 px padding instead of centring (R6.5). The 24 px headline drops to 18 px SemiBold.

## 5. Explorer split (phase E, R6.3)

Explorer is a whole page today: tree, tab groups, outline, Assistant. In phase E:
- The tree moves into the **Project** tool window (`ExplorerTreeViewModel`, extracted from
  `ExplorerViewModel`).
- Open files become `FileDocument`s in the centre, wrapping the existing `OpenFileTabViewModel` and
  editor control, so the step tab and files share one tab strip.
- The outline becomes the right-side **Structure** tool window (optional), and Assistant moves to
  the right strip.
- Split groups stay inside a `FileDocument` host for now (out of scope to generalise).

Until phase E, the Project icon opens the existing Explorer page as a `ToolPageDocument`. That
already meets R5.6, because the step tab stays one click away.

## 6. Look (R8)

New `Paarde.Avalonia/Styles/Workbench.axaml`, included after FluentAvaloniaTheme. It holds
`ThemeDictionaries` Light/Dark with these tokens (starting values, tuned against AA during T7):

| Token | Dark | Light |
|---|---|---|
| `ToolbarBackgroundBrush` | `#2B3A67` | `#3C5BA9` |
| `ToolbarForegroundBrush` | `#E8ECF6` | `#FFFFFF` |
| `ChromeBackgroundBrush` (strips, panels) | `#1E1F22` | `#F2F3F5` |
| `CentreBackgroundBrush` | `#191A1C` | `#FFFFFF` |
| `PanelHeaderForegroundBrush` | `#DFE1E5` | `#1E1F22` |
| `SeparatorBrush` | `#2B2D30` | `#DCDEE3` |
| `StripPillBrush` | `SystemAccentColorLight2` | `SystemAccentColorDark1` |
| `StripIconBrush` / `StripIconActiveBrush` | `#B4B8BF` / on-accent text | `#4E5157` / on-accent text |
| `RowSelectedBrush` + `RowSelectedEdgeBrush` | accent 22% / accent | accent 14% / accent |
| `TabSelectedUnderlineBrush` | accent | accent |
| `StatusBarBackgroundBrush` / `…ForegroundBrush` | `#1E1F22` / `#9DA0A8` | `#F2F3F5` / `#4E5157` |
| `BadgeBackgroundBrush` | `#C94545` | `#C42B1C` |
| `ProjectBadge0…7` | 8 mid-saturation hues with dark initials text | same |

Tuned in T7: the pill and accent edges use FluentAvalonia's own `AccentFillColorDefault` pair
(`SystemAccentColorDark1` in Light, `SystemAccentColorLight2` in Dark) at full opacity, with
`TextOnAccentFillColorPrimary` on top, so they stay legible whatever accent the OS gives; the dark
badge went from `#DB5C5C` (3.7:1 with white) to `#C94545` (4.75:1). Tokens added beyond this table:
toolbar hover/pressed, chrome foreground and secondary foreground, strip and row hover, tab
foreground/hover/selected, `StepCurrentBrush`, `BadgeForegroundBrush`, `ProjectBadgeForegroundBrush`.

"Accent" is `AccentFillColorDefaultBrush`, the indigo Paarde's primary buttons already use (R8.3).
Sizes are `x:Double` resources (`ToolbarHeight` 40, `StripWidth` 40, `RowHeight` 28,
`StatusBarHeight` 26, `ChromeFontSize` 13, `StatusFontSize` 12) (R8.4). `ThemeResourceTests` already
walks every `DynamicResource` in both variants, so the new keys are covered once views use them. A
new `ContrastTests` computes the WCAG ratio of each foreground/background token pair (R8.5).

New icons added to `NavIcons` through the subset script: `account_tree` (Flow), `folder` (Project),
`build`, `play_arrow`, `stop`, `search`, `error`, `arrow_back`, `arrow_forward`,
`more_vert`, `remove`, `smart_toy` (Assistant), `call_split` (branch). `NavIconsTests` guards them
(R8.6).

## 7. Avalonia views

| File | Role |
|---|---|
| `Views/MainWindow.axaml` | `ExtendClientAreaToDecorationsHint` (already on). The toolbar sits in the title area, with `IsHitTestVisible` regions for its buttons and the rest as a drag area (`BeginMoveDrag` on press, maximize on double-tap). On macOS, a left inset for the traffic lights; on Windows/Linux, a right inset for the system caption buttons via `WindowDecorationMargin` (R1.1) |
| `Views/Workbench/MainToolbar.axaml` | R1. The stepper re-templates the existing `flow-step` button styles for the dark toolbar |
| `Views/Workbench/ToolStrip.axaml` | One vertical `ItemsControl` of `ToggleButton`s bound to `ToolWindowViewModel` (R2) |
| `Controls/ToolWindowFrame.cs` + theme | A templated control: `Header`, `HeaderContent` (view switcher), `OptionsMenu`, `HideCommand`, `Content`; Esc moves focus to the centre (R3.1, R3.4) |
| `Views/Workbench/FlowToolWindow.axaml` | `TreeView` over `FlowTreeNode` with shape glyphs (R5.2) |
| `Views/Workbench/DocumentHost.axaml` | Tab strip + breadcrumb + one kept-alive content per document (§1.3) |
| `Views/Workbench/StepDocumentView.axaml` | Header + `ui:Frame` + action bar (§4) |
| `Views/Workbench/BottomPanel.axaml` | The four tabs moved out of `ShellView`'s Expander; the code-behind wiring for `InputReceived`/`Resized` moves with them (R4) |
| `Views/Workbench/StatusBar.axaml` | R7 |
| `Views/ShellView.axaml` | Rewritten as a 3-row grid: toolbar / [left strip, left tool window, splitter, centre (documents over splitter over bottom panel), splitter, right tool window, right strip] / status bar. The `NavigationView` is deleted (R9.3). The Quick Open, palette and symbol popups stay, anchored to the centre |

A `DataTemplate` map in `ShellView` resolves each tool window's content view model to its view.
Views that are pages today (`GitView`, `HistoryView`) are reused inside `ToolWindowFrame`. Their
page-level margins are trimmed with a `Classes="in-tool-window"` style rather than by forking them.

## 8. Tests (R10)

- **Presentation unit tests:** `WorkbenchLayoutViewModel` (one per side, toggle, clamping,
  persistence, first start, WorkbenchDock migration); `WorkbenchDocumentsViewModel` (step tab
  pinned and uncloseable, de-dup, close selects neighbour); `NavigationHistoryViewModel` (no
  record during Back/Forward, cap, skipping unreachable); `MainToolbarViewModel` (initials cases,
  hash stable across runs, no-project state); `FlowTreeViewModel` (shapes per state, blocked rows
  disabled with reason, expansion kept across rebuilds, coalesced rebuild);
  `ToolWindowCatalog` (unique ids, glyphs) and `ShellShortcuts` (no gesture listed twice, R5.8).
- **Render tests:** `FlowRenderSession` hosts `ShellView` itself now that `NavigationView` is
  gone. It renders 5 steps × 2 variants, plus 3 toolbar widths, plus 1024×700. It asserts that
  nothing is clipped (the primary action's bounds are inside the window) and saves shots (R10.2,
  R10.4).
- **`ContrastTests`** for R8.5; existing `ThemeResourceTests`, `PresentationAssemblyReferenceTests`
  and `StaleWordingTests` unchanged.

## 9. usability-improvement alignment

usability-improvement's `tasks.md` is approved (its `spec.json` stores a hash), so it is **not
edited**. This table is the agreed re-pointing for when those tasks are built after this shell:

| usability task | Was | Now |
|---|---|---|
| T3 purpose + Next: lines | old page header | compact header in the step tab (§4) |
| T4 `ShapeKind` on rail steps | rail button | reuse `FlowShape` (§3); render in stepper **and** Flow tree |
| T5 `PhaseSummary` | above phase tabs | unchanged location; also Flow tree's Spec node `detail` |
| T19 token indicator | status bar (tools pages only) | status bar slot R7.5 (always shown) |
| T23 tour anchors | rail, header, footer | stepper, Flow tool window, action bar, strips |

## 10. WinUI follow-up

Same view models. `AppWindow.TitleBar.ExtendsContentIntoTitleBar` + `SetTitleBar` for the drag
region, `NavigationView` replaced by the same grid, `TabView` for documents, `TreeView` for Flow,
and the tokens in `Styles/Workbench.xaml`. FlaUI smoke tests are updated for the new automation
names. Built and checked by the user on Windows (Epic 36 decision).

## 11. Risks

- **Title-bar hit testing on Linux (Wayland):** client-side decorations differ by compositor. If
  `ExtendClientArea` misbehaves, fall back to system decorations with the toolbar as the first row,
  behind a check in `MainWindow`, not a setting.
- **Keeping every tab's view alive** costs memory with many file tabs. Tool pages are few. File
  tabs already keep their editors in Explorer today, so this isn't new.
- **The Flow tree rebuild cost** on big task lists is bounded by coalescing; tasks documents are
  tens of rows.
