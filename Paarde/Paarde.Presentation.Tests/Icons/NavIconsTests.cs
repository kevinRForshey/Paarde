using System.Reflection;
using Paarde.Presentation.Icons;

namespace Paarde.Presentation.Tests.Icons;

// specs/spec-working-set R2.4: every nav glyph exists in the bundled font's codepoints file, maps to
// the symbol it claims, and no two nav items share a glyph (R2.1).
public class NavIconsTests
{
    private static readonly string CodepointsPath = Path.Combine(
        AppContext.BaseDirectory, "Assets", "Fonts", "MaterialSymbolsOutlined-Subset.codepoints");

    private static Dictionary<string, string> GlyphConstants() =>
        typeof(NavIcons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string)
                        && f.Name is not nameof(NavIcons.FontFamilyName) and not nameof(NavIcons.FontFileName))
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

    private static Dictionary<string, int> ReadCodepoints() =>
        File.ReadAllLines(CodepointsPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(p => p[0], p => Convert.ToInt32(p[1], 16));

    [Fact]
    public void EveryGlyphConstantHasASymbolName()
    {
        Assert.Equal(GlyphConstants().Keys.Order(), NavIcons.SymbolNames.Keys.Order());
    }

    [Fact]
    public void EveryGlyphMatchesItsSymbolInTheBundledFont()
    {
        var codepoints = ReadCodepoints();

        foreach (var (name, glyph) in GlyphConstants())
        {
            var symbol = NavIcons.SymbolNames[name];
            Assert.True(codepoints.TryGetValue(symbol, out var expected), $"'{symbol}' ({name}) is not in the bundled font");
            Assert.Equal(1, glyph.Length);
            Assert.True(expected == glyph[0], $"{name}: expected U+{expected:X4} for '{symbol}', got U+{(int)glyph[0]:X4}");
        }
    }

    [Fact]
    public void NoTwoNavItemsShareAGlyph()
    {
        var glyphs = GlyphConstants().Values.ToList();
        Assert.Equal(glyphs.Count, glyphs.Distinct().Count());
    }
}
