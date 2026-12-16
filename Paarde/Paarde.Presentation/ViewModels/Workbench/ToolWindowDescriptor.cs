namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R2: which edge of the window a tool window docks to.
public enum ToolWindowSide
{
    Left,
    Right,
    Bottom,
}

// Where a tool window's icon sits on its strip: the left strip has a top group (docks left) and a
// bottom group (opens in the bottom panel), as in JetBrains' New UI.
public enum StripGroup
{
    Top,
    Bottom,
}

// One tool window: its stable id (persisted in Layout.Shell.*), title, glyph, where it docks, the
// shortcut shown in its tooltip, and the view model the front end maps to its content view.
// OpensAsTab: the icon opens ContentViewModel's page as a centre tab instead of docking a window
// (Project until the Explorer split, design §5; History, whose three panes don't fit a side).
public sealed record ToolWindowDescriptor(
    string Id,
    string Title,
    string Glyph,
    ToolWindowSide Side,
    StripGroup Group,
    string? Shortcut,
    Type ContentViewModel,
    bool OpensAsTab = false);
