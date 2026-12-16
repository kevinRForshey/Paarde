using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Helpers;

// specs/passenger-style-shell R1.3.1: MainToolbarViewModel.BadgeColorIndex → one of the eight
// ProjectBadgeNBrush tokens (Styles/Workbench.axaml). They're the same in both theme variants, so
// a plain lookup is enough.
public sealed class ProjectBadgeBrushConverter : IValueConverter
{
    public static ProjectBadgeBrushConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var index = value is int i ? Math.Clamp(i, 0, MainToolbarViewModel.BadgeColorCount - 1) : 0;
        return Application.Current?.TryGetResource($"ProjectBadge{index}Brush", null, out var brush) == true
            ? brush as IBrush
            : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

// R5.2: each Flow tree row's state as a shape, so it reads without colour (the tooltip says it in
// words). Plain Unicode shapes rather than Material Symbols: the bundled subset doesn't carry them.
public sealed class FlowShapeGlyphConverter : IValueConverter
{
    public static FlowShapeGlyphConverter Instance { get; } = new();

    public static string GlyphFor(FlowShape shape) => shape switch
    {
        FlowShape.Current => "◉",
        FlowShape.Done or FlowShape.Approved or FlowShape.Checked or FlowShape.Passed => "✓",
        FlowShape.Waiting => "◌",
        FlowShape.Blocked => "⊘",
        FlowShape.Draft => "◐",
        FlowShape.Running => "▶",
        FlowShape.Failed => "✗",
        FlowShape.Changed => "●",
        _ => "○",
    };

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is FlowShape shape ? GlyphFor(shape) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
