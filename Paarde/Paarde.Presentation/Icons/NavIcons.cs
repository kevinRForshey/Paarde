namespace Paarde.Presentation.Icons;

// specs/spec-working-set R2.2 / R2.4: the Material Symbols Outlined glyph for each nav item, as
// the character to put in a FontIcon's Glyph. Codepoints come from
// Assets/Fonts/MaterialSymbolsOutlined-Subset.codepoints (regenerate the font with
// tools/icons/subset-material-symbols.sh); NavIconsTests checks every constant against that file,
// so a wrong or missing glyph fails the build's tests rather than rendering as a blank box.
public static class NavIcons
{
    // The font family name inside the bundled .ttf. Each front end prefixes its own asset URI.
    public const string FontFamilyName = "Material Symbols Outlined";

    public const string FontFileName = "MaterialSymbolsOutlined-Subset.ttf";

    public const string Home = "";        // home
    public const string Compose = "";     // edit_note
    public const string Review = "";      // rate_review
    public const string Explorer = "";    // folder_open
    public const string Specs = "";       // description
    public const string ToDo = "";        // checklist
    public const string Terminal = "";    // terminal
    public const string History = "";     // history
    public const string Settings = "";    // settings
    public const string Test = "";        // fact_check
    public const string Git = "";         // commit

    // Ligature name for each constant above, used by NavIconsTests to look the codepoint up.
    public static IReadOnlyDictionary<string, string> SymbolNames { get; } = new Dictionary<string, string>
    {
        [nameof(Home)] = "home",
        [nameof(Compose)] = "edit_note",
        [nameof(Review)] = "rate_review",
        [nameof(Explorer)] = "folder_open",
        [nameof(Specs)] = "description",
        [nameof(ToDo)] = "checklist",
        [nameof(Terminal)] = "terminal",
        [nameof(History)] = "history",
        [nameof(Settings)] = "settings",
        [nameof(Test)] = "fact_check",
        [nameof(Git)] = "commit",
    };
}
