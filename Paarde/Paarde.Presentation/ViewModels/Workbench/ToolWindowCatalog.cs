using Paarde.Presentation.Icons;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R2.2: the single place that decides which tool windows exist, on
// which strip and in what order. Ids are persisted (Layout.Shell.*), so never rename one.
public static class ToolWindowCatalog
{
    public const string Flow = "flow";
    public const string Project = "project";
    public const string Specs = "specs";
    public const string Git = "git";
    public const string Terminal = "terminal";
    public const string Build = "build";
    public const string Run = "run";
    public const string Problems = "problems";
    public const string Assistant = "assistant";
    public const string History = "history";

    public static IReadOnlyList<ToolWindowDescriptor> All { get; } =
    [
        // Left strip, top group: dock left.
        new(Flow, "Flow", NavIcons.Flow, ToolWindowSide.Left, StripGroup.Top, "Alt+0", typeof(FlowTreeViewModel)),
        // T20: the file tree docks on the left; a file chosen there opens in the Explorer tab.
        new(Project, "Project", NavIcons.Folder, ToolWindowSide.Left, StripGroup.Top, "Alt+6", typeof(ExplorerTreeViewModel)),
        new(Specs, "Spec files", NavIcons.Specs, ToolWindowSide.Left, StripGroup.Top, "Alt+7", typeof(SpecTodoViewModel)),
        // "Changes", not "Git": the step is "Save" (FlowNamingTests), and Git is how it's done.
        new(Git, "Changes", NavIcons.Git, ToolWindowSide.Left, StripGroup.Top, "Alt+8", typeof(GitViewModel)),

        // Left strip, bottom group: open in the bottom panel (R4.1). All four are parts of the
        // existing WorkbenchDockViewModel.
        new(Terminal, "Terminal", NavIcons.Terminal, ToolWindowSide.Bottom, StripGroup.Bottom, "Alt+F12", typeof(WorkbenchDockViewModel)),
        new(Build, "Build", NavIcons.Build, ToolWindowSide.Bottom, StripGroup.Bottom, null, typeof(WorkbenchDockViewModel)),
        new(Run, "Run", NavIcons.Run, ToolWindowSide.Bottom, StripGroup.Bottom, null, typeof(WorkbenchDockViewModel)),
        new(Problems, "Problems", NavIcons.Error, ToolWindowSide.Bottom, StripGroup.Bottom, "Alt+9", typeof(WorkbenchDockViewModel)),

        // Right strip. "Agent", as the Explorer's agent panel calls it: "Assistant" is a retired
        // page name (sdd-workflow T27, StaleWordingTests).
        // History opens as a tab: its session list, file list and diff need the centre's width.
        new(Assistant, "Agent", NavIcons.Assistant, ToolWindowSide.Right, StripGroup.Top, null, typeof(AssistantPanelViewModel)),
        new(History, "History", NavIcons.History, ToolWindowSide.Right, StripGroup.Top, null, typeof(HistoryViewModel), OpensAsTab: true),
    ];

    public static ToolWindowDescriptor? Find(string? id) => All.FirstOrDefault(d => d.Id == id);
}
