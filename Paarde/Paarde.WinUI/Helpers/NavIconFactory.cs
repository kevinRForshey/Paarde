using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Paarde.WinUI.Helpers;

// specs/spec-working-set R2.1/R2.3: nav icons built in code (Flow/Wizard items, the Settings item)
// use the same font and size resources as ShellView.xaml's FontIcon elements
// (Styles/NavIconResources.xaml). Glyphs come from Paarde.Presentation.Icons.NavIcons.
public static class NavIconFactory
{
    public const string FontUri = "ms-appx:///Assets/Fonts/MaterialSymbolsOutlined-Subset.ttf#Material Symbols Outlined";

    public static FontIcon Create(string glyph)
    {
        var resources = Application.Current.Resources;
        var fontFamily = resources.TryGetValue("MaterialSymbolsFont", out var f) && f is FontFamily family
            ? family
            : new FontFamily(FontUri);
        var fontSize = resources.TryGetValue("NavIconFontSize", out var s) && s is double size ? size : 20;

        return new FontIcon { Glyph = glyph, FontFamily = fontFamily, FontSize = fontSize };
    }
}
