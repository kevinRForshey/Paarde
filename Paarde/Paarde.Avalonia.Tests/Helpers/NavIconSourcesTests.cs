using System.Buffers.Binary;
using System.Reflection;

using Avalonia.Platform;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Icons;

namespace Paarde.Avalonia.Tests.Helpers;

// specs/spec-working-set R2.1/R2.4: the font Paarde.Avalonia embeds really contains every nav
// glyph - a missing one would otherwise render as an empty box, which no other test would notice.
public class NavIconSourcesTests
{
    private static readonly Uri FontAsset = new("avares://Paarde.Avalonia/Assets/Fonts/" + NavIcons.FontFileName);

    [Fact]
    public void FontUri_PointsAtTheEmbeddedFontsFolderAndFamily()
    {
        Assert.Equal("avares://Paarde.Avalonia/Assets/Fonts#" + NavIcons.FontFamilyName, NavIconSources.FontUri);
    }

    [Fact]
    public void EmbeddedFont_MapsEveryNavGlyph()
    {
        // No Application in unit tests, so use the loader Avalonia's AppBuilder would register.
        IAssetLoader loader = new StandardAssetLoader();
        Assert.True(loader.Exists(FontAsset), $"{FontAsset} is not embedded in Paarde.Avalonia");

        using var stream = loader.Open(FontAsset);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var mapped = ReadCmapCodepoints(buffer.ToArray());

        var glyphs = typeof(NavIcons)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.Name is not nameof(NavIcons.FontFamilyName) and not nameof(NavIcons.FontFileName))
            .Select(f => (f.Name, Glyph: (string)f.GetRawConstantValue()!));

        foreach (var (name, glyph) in glyphs)
        {
            Assert.True(mapped.Contains(glyph[0]), $"{name} (U+{(int)glyph[0]:X4}) is not in the embedded font");
        }
    }

    [Fact]
    public void Create_UsesTheGlyphAndTheNavIconFont()
    {
        var source = NavIconSources.Create(NavIcons.Terminal);

        Assert.Equal(NavIcons.Terminal, source.Glyph);
        Assert.Equal(NavIcons.FontFamilyName, source.FontFamily.FamilyNames.PrimaryFamilyName);
        Assert.Equal(NavIconSources.DefaultFontSize, source.FontSize);
    }

    // Reads the BMP codepoints of the font's format-4 cmap subtable (all Material Symbols live in
    // the Private Use Area, so format 4 covers them).
    private static HashSet<int> ReadCmapCodepoints(byte[] font)
    {
        ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));
        uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at));

        var cmap = -1;
        for (int i = 0, tables = U16(4); i < tables; i++)
        {
            var record = 12 + i * 16;
            if (U32(record) == 0x636D6170) // 'cmap'
            {
                cmap = (int)U32(record + 8);
            }
        }

        Assert.True(cmap >= 0, "font has no cmap table");

        var result = new HashSet<int>();
        for (int i = 0, subtables = U16(cmap + 2); i < subtables; i++)
        {
            var sub = cmap + (int)U32(cmap + 4 + i * 8 + 4);
            if (U16(sub) != 4)
            {
                continue;
            }

            var segments = U16(sub + 6) / 2;
            var ends = sub + 14;
            var starts = ends + segments * 2 + 2;
            var deltas = starts + segments * 2;
            var offsets = deltas + segments * 2;
            for (var s = 0; s < segments; s++)
            {
                int end = U16(ends + s * 2), start = U16(starts + s * 2);
                var delta = (short)U16(deltas + s * 2);
                var rangeOffset = U16(offsets + s * 2);
                for (var c = start; c <= end && c != 0xFFFF; c++)
                {
                    var glyphId = rangeOffset == 0
                        ? (c + delta) & 0xFFFF
                        : U16(offsets + s * 2 + rangeOffset + (c - start) * 2) is var g and not 0 ? (g + delta) & 0xFFFF : 0;
                    if (glyphId != 0)
                    {
                        result.Add(c);
                    }
                }
            }
        }

        return result;
    }
}
