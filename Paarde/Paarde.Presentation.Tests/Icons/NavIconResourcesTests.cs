using System.Reflection;
using System.Xml.Linq;

using Paarde.Presentation.Icons;

namespace Paarde.Presentation.Tests.Icons;

// specs/spec-working-set R2.4: Paarde.WinUI/Styles/NavIconResources.xaml repeats NavIcons' glyphs as
// x:String resources (WinUI XAML can't x:Static a const). This keeps the copy identical.
public class NavIconResourcesTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly XDocument Resources =
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "WinUI", "NavIconResources.xaml"));

    private static Dictionary<string, string> GlyphConstants() =>
        typeof(NavIcons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.Name is not nameof(NavIcons.FontFamilyName) and not nameof(NavIcons.FontFileName))
            .ToDictionary(f => "NavIcon." + f.Name, f => (string)f.GetRawConstantValue()!);

    [Fact]
    public void WinUIGlyphResourcesMatchNavIcons()
    {
        var resources = Resources.Root!.Elements(X + "String")
            .ToDictionary(e => (string)e.Attribute(X + "Key")!, e => e.Value);

        Assert.Equal(GlyphConstants().OrderBy(p => p.Key), resources.OrderBy(p => p.Key));
    }

    [Fact]
    public void WinUIFontResourcePointsAtTheBundledFontAndFamily()
    {
        var font = Resources.Root!.Elements().Single(e => (string?)e.Attribute(X + "Key") == "MaterialSymbolsFont");

        Assert.Equal($"ms-appx:///Assets/Fonts/{NavIcons.FontFileName}#{NavIcons.FontFamilyName}", font.Value);
    }
}
