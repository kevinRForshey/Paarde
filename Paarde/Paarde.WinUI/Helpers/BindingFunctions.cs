using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media;

using Paarde.Core.Models;
using Paarde.Presentation.Models;

using Windows.UI;
using Windows.UI.Text;

namespace Paarde.WinUI.Helpers;

// x:Bind function bindings standing in for Paarde.Avalonia's IValueConverters and its built-in
// StringConverters/ObjectConverters/`!` negation - compile-checked like the rest of x:Bind, and
// no converter resources to declare.
public static class BindingFunctions
{
    // Same values as Paarde.Avalonia's DiffLineKindToBackgroundConverter.
    private static readonly SolidColorBrush AddedLineBrush = new(Color.FromArgb(40, 46, 160, 67));
    private static readonly SolidColorBrush RemovedLineBrush = new(Color.FromArgb(40, 218, 54, 51));
    private static readonly SolidColorBrush UnchangedLineBrush = new(Colors.Transparent);

    public static bool IsNotEmpty(string? value) => !string.IsNullOrEmpty(value);

    // Avalonia's `!` binding negation.
    public static bool Not(bool value) => !value;

    // Avalonia's StringFormat, for accessible names built from a fixed prefix and a value.
    public static string Concat(string prefix, string? value) => prefix + value;

    public static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility CollapsedIf(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfNotNull(object? value) => value is null ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfNotEmpty(string? value) => VisibleIf(IsNotEmpty(value));

    public static bool IsEnumValue(Enum value, string name) => Enum.Parse(value.GetType(), name).Equals(value);

    // WinUI's TextBlock isn't a Control, so it has no IsEnabled to grey itself out with (Avalonia's
    // command palette binds TextBlock.IsEnabled); dimming is the closest equivalent.
    public static double OpacityIfEnabled(bool enabled) => enabled ? 1.0 : 0.4;

    // specs/spec-todo: done rows are dimmed, same opacity as Avalonia's Grid.done style.
    public static double DimIfDone(bool done) => done ? 0.55 : 1.0;

    // Same member names and order as InfoBarSeverity (asserted for FluentAvalonia's copy in
    // Paarde.Avalonia.Tests), so a plain cast.
    public static InfoBarSeverity ToInfoBarSeverity(NotificationSeverity severity) => (InfoBarSeverity)(int)severity;

    public static Brush DiffLineBackground(DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => AddedLineBrush,
        DiffLineKind.Removed => RemovedLineBrush,
        _ => UnchangedLineBrush,
    };

    // Side-by-side cells have a null kind for padding rows (no line on that side).
    public static Brush DiffCellBackground(DiffLineKind? kind) => kind is { } k ? DiffLineBackground(k) : UnchangedLineBrush;

    // Epic 35: the flow rail's and guidance band's step markers - Avalonia does these with
    // .current/.done style classes; WinUI has no style classes, so they're computed here. A marker
    // is filled with the accent colour once its step is current or done.
    public static Brush StepMarkerBackground(bool current, bool done) =>
        current || done ? ThemeBrush("AccentFillColorDefaultBrush") : UnchangedLineBrush;

    public static Brush StepMarkerBorder(bool current, bool done) =>
        ThemeBrush(current || done ? "AccentFillColorDefaultBrush" : "ControlStrongStrokeColorDefaultBrush");

    public static Brush StepMarkerForeground(bool current, bool done) =>
        ThemeBrush(current || done ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");

    // The current sub-step chip gets an accent outline.
    public static Brush StepChipBorder(bool current) =>
        ThemeBrush(current ? "AccentFillColorDefaultBrush" : "ControlStrokeColorDefaultBrush");

    public static Thickness StepChipBorderThickness(bool current) => new(current ? 2 : 1);

    public static FontWeight SemiBoldIf(bool value) => value ? FontWeights.SemiBold : FontWeights.Normal;

    // Same opacities as Avalonia's Button.flow-step / Border.flow-substep styles.
    public static double StepOpacity(bool current, bool done) => current ? 1.0 : done ? 0.9 : 0.75;

    public static double SubStepOpacity(bool current, bool done) => current ? 1.0 : done ? 0.85 : 0.6;

    // Test step: a check's ✓ / ✗ glyph in the success / critical colour.
    public static Brush CheckGlyphForeground(bool passed, bool failed) =>
        ThemeBrush(passed ? "SystemFillColorSuccessBrush" : failed ? "SystemFillColorCriticalBrush" : "TextFillColorPrimaryBrush");

    // Spec step: an open task is highlighted while the spec is reworked after a failed test.
    public static Brush HighlightIf(bool value) =>
        value ? ThemeBrush("SystemFillColorCautionBackgroundBrush") : UnchangedLineBrush;

    // Spec step: headings in the checklist get a little space above them.
    public static Thickness HeadingMargin(bool heading) => new(0, heading ? 6 : 0, 0, 0);

    private static Brush ThemeBrush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) && value is Brush brush ? brush : UnchangedLineBrush;
}
