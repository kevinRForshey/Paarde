namespace Paarde.Presentation.Services;

// specs/tool-window-shell R3.3 / R9.4: the workbench layout, shared by both front ends. A side's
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

    // specs/code-mode T7 (R4.4): Code mode keeps its own layout under Layout.Shell.Code.*. Spec mode
    // keeps the keys above, so nobody's layout resets.
    public static LayoutKeys For(Paarde.Core.Models.WorkMode mode) => mode == Paarde.Core.Models.WorkMode.Code ? Code : Spec;

    private static readonly LayoutKeys Spec = new(Left, Right, Bottom, LastBottom, LeftWidth, RightWidth, BottomHeight);

    private static readonly LayoutKeys Code = new(
        "Layout.Shell.Code.Left", "Layout.Shell.Code.Right", "Layout.Shell.Code.Bottom", "Layout.Shell.Code.LastBottom",
        "Layout.Shell.Code.LeftWidth", "Layout.Shell.Code.RightWidth", "Layout.Shell.Code.BottomHeight");
}

public sealed record LayoutKeys(string Left, string Right, string Bottom, string LastBottom, string LeftWidth, string RightWidth, string BottomHeight);
