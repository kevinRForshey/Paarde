using System.Globalization;
using System.Xml.Linq;

using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Tests.Styles;

// specs/passenger-style-shell R8.5: every text and icon colour in Styles/Workbench.axaml meets
// WCAG AA on the backgrounds it's drawn on, in both variants: 4.5:1 for text, 3:1 for icons and
// shapes. Accent tokens aren't listed: they follow FluentAvalonia's own accent/on-accent pairs.
public class ContrastTests
{
    private const double Text = 4.5;
    private const double Icon = 3.0;

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly XDocument Tokens =
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Styles", "Workbench.axaml"));

    // (foreground, background, minimum ratio)
    public static TheoryData<string, string, string, double> Pairs()
    {
        var data = new TheoryData<string, string, string, double>();
        foreach (var variant in new[] { "Light", "Dark" })
        {
            void Add(string fg, string bg, double min) => data.Add(variant, fg, bg, min);

            foreach (var bg in new[] { "ToolbarBackgroundBrush", "ToolbarHoverBrush", "ToolbarPressedBrush" })
            {
                Add("ToolbarForegroundBrush", bg, Text);
            }

            foreach (var bg in new[] { "ChromeBackgroundBrush", "StripHoverBrush", "RowHoverBrush" })
            {
                Add("ChromeForegroundBrush", bg, Text);
                Add("ChromeSecondaryForegroundBrush", bg, Text);
                Add("StripIconBrush", bg, Icon);
            }

            Add("PanelHeaderForegroundBrush", "ChromeBackgroundBrush", Text);
            Add("TabForegroundBrush", "CentreBackgroundBrush", Text);
            Add("TabForegroundBrush", "TabHoverBackgroundBrush", Text);
            Add("TabSelectedForegroundBrush", "CentreBackgroundBrush", Text);
            Add("StatusBarForegroundBrush", "StatusBarBackgroundBrush", Text);
            Add("BadgeForegroundBrush", "BadgeBackgroundBrush", Text);
            // Count badges only sit on strip icons, so on the chrome.
            Add("BadgeBackgroundBrush", "ChromeBackgroundBrush", Icon);
            for (var i = 0; i < MainToolbarViewModel.BadgeColorCount; i++)
            {
                Add("ProjectBadgeForegroundBrush", $"ProjectBadge{i}Brush", Text);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void TokenPair_MeetsAA(string variant, string foreground, string background, double minimum)
    {
        var ratio = Ratio(Color(variant, foreground), Color(variant, background));

        Assert.True(ratio >= minimum, $"{variant}: {foreground} on {background} is {ratio:0.00}:1, needs {minimum}:1");
    }

    [Fact]
    public void BothVariants_DefineTheSameTokens()
    {
        Assert.Equal(Keys("Light"), Keys("Dark"));
    }

    [Fact]
    public void ThereIsABadgeColourForEveryIndex()
    {
        for (var i = 0; i < MainToolbarViewModel.BadgeColorCount; i++)
        {
            Assert.NotNull(Shared().SingleOrDefault(e => Key(e) == $"ProjectBadge{i}Brush"));
        }
    }

    private static IEnumerable<XElement> Variant(string variant) =>
        Tokens.Root!.Descendants().Single(e => e.Name.LocalName == "ResourceDictionary" && Key(e) == variant).Elements();

    private static IEnumerable<XElement> Shared() => Tokens.Root!.Elements().Where(e => Key(e) is not null);

    private static string? Key(XElement e) => (string?)e.Attribute(X + "Key");

    private static List<string> Keys(string variant) => [.. Variant(variant).Select(e => Key(e)!).Order(StringComparer.Ordinal)];

    // A variant's own token, else a shared one (the badge colours).
    private static (double R, double G, double B) Color(string variant, string key)
    {
        var element = Variant(variant).Concat(Shared()).First(e => Key(e) == key);
        var text = (string)element.Attribute("Color")!;
        Assert.True(text.StartsWith('#') && text.Length == 7, $"{variant}: {key} is {text}, not a literal #RRGGBB the check can read");
        var rgb = int.Parse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (((rgb >> 16) & 0xFF) / 255.0, ((rgb >> 8) & 0xFF) / 255.0, (rgb & 0xFF) / 255.0);
    }

    // WCAG 2.x relative luminance and contrast ratio.
    public static double Ratio((double R, double G, double B) a, (double R, double G, double B) b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance((double R, double G, double B) c) =>
        (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));

    private static double Channel(double v) => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    [Fact]
    public void Ratio_MatchesKnownValues()
    {
        Assert.Equal(21, Ratio((0, 0, 0), (1, 1, 1)), 2);
        Assert.Equal(1, Ratio((0.5, 0.5, 0.5), (0.5, 0.5, 0.5)), 2);
    }
}
