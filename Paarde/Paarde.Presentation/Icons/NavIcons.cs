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

    // specs/tool-window-shell §6: workbench toolbar, tool strips and tool window headers.
    public const string Flow = "";         // account_tree
    public const string Folder = "";       // folder
    public const string Build = "";        // build
    public const string Run = "";          // play_arrow
    public const string Stop = "";         // stop
    public const string Search = "";       // search
    public const string Error = "";        // error
    public const string Warning = "";      // warning
    public const string Back = "";         // arrow_back
    public const string Forward = "";      // arrow_forward
    public const string More = "";         // more_vert
    public const string Minimize = "";     // remove
    public const string Assistant = "";    // smart_toy
    public const string Branch = "";       // call_split
    public const string ChevronRight = ""; // chevron_right
    public const string ExpandMore = "";   // expand_more
    public const string Close = "";        // close
    public const string Pin = "";          // push_pin (T21 follow-up: pinned centre tabs)
    public const string Code = "";         // edit (specs/code-mode: the Code segment at Minimal density)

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
        [nameof(Flow)] = "account_tree",
        [nameof(Folder)] = "folder",
        [nameof(Build)] = "build",
        [nameof(Run)] = "play_arrow",
        [nameof(Stop)] = "stop",
        [nameof(Search)] = "search",
        [nameof(Error)] = "error",
        [nameof(Warning)] = "warning",
        [nameof(Back)] = "arrow_back",
        [nameof(Forward)] = "arrow_forward",
        [nameof(More)] = "more_vert",
        [nameof(Minimize)] = "remove",
        [nameof(Assistant)] = "smart_toy",
        [nameof(Branch)] = "call_split",
        [nameof(ChevronRight)] = "chevron_right",
        [nameof(ExpandMore)] = "expand_more",
        [nameof(Close)] = "close",
        [nameof(Code)] = "edit",
        [nameof(Pin)] = "push_pin",
    };
}
