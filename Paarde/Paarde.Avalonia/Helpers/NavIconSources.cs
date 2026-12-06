using Avalonia;
using Avalonia.Media;
using FluentAvalonia.UI.Controls;

namespace Paarde.Avalonia.Helpers;

// specs/spec-working-set R2.1/R2.3: nav icons built in code (Flow/Wizard items, the Settings item)
// use the same font and size resources as ShellView.axaml's FontIconSource elements.
public static class NavIconSources
{
    public const string FontUri = "avares://Paarde.Avalonia/Assets/Fonts#Material Symbols Outlined";

    public const double DefaultFontSize = 20;

    public static FontIconSource Create(string glyph)
    {
        var resources = Application.Current?.Resources;
        var fontFamily = resources?.TryGetResource("MaterialSymbolsFont", null, out var f) == true && f is FontFamily family
            ? family
            : new FontFamily(FontUri);
        var fontSize = resources?.TryGetResource("NavIconFontSize", null, out var s) == true && s is double size
            ? size
            : DefaultFontSize;

        return new FontIconSource { Glyph = glyph, FontFamily = fontFamily, FontSize = fontSize };
    }
}
