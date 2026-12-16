namespace Paarde.Presentation.Services;

// specs/passenger-style-shell R3.3 / R9.4: the workbench layout, shared by both front ends. A side's
// value is a ToolWindowCatalog id, or "" when the user closed that side (unset means first start).
public static class ShellLayoutSettingsKeys
{
    public const string Left = "Layout.Shell.Left";
    public const string Right = "Layout.Shell.Right";
    public const string Bottom = "Layout.Shell.Bottom";

    // The bottom window that reopens when the panel is shown again (the old dock's active tab).
    public const string LastBottom = "Layout.Shell.LastBottom";

    public const string LeftWidth = "Layout.Shell.LeftWidth";
    public const string RightWidth = "Layout.Shell.RightWidth";
    public const string BottomHeight = "Layout.Shell.BottomHeight";
}
