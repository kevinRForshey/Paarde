using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.WinUI.Helpers;

// specs/passenger-style-shell T23: x:Bind functions for the workbench views - WinUI's stand-ins
// for Paarde.Avalonia's WorkbenchConverters and StringFormat bindings.
public static class WorkbenchBindings
{
    // R5.2: each Flow tree row's state as a shape (shared with Avalonia).
    public static string FlowShapeGlyph(FlowShape shape) => FlowShapes.Glyph(shape);

    // R1.3.1: one of the eight ProjectBadgeNBrush tokens (Styles/Workbench.xaml).
    public static Brush ProjectBadgeBrush(int index)
    {
        var clamped = Math.Clamp(index, 0, MainToolbarViewModel.BadgeColorCount - 1);
        return Application.Current.Resources.TryGetValue($"ProjectBadge{clamped}Brush", out var brush) && brush is Brush b
            ? b
            : new SolidColorBrush(Colors.Gray);
    }

    public static string Format(string format, string? value) => string.Format(format, value);

    public static string ChangedCount(int count) => $"· {count} changed";

    public static double DimIfDisabled(bool enabled) => enabled ? 1.0 : 0.5;
}
