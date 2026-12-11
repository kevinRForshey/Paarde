using System.Text.RegularExpressions;

namespace Paarde.Presentation.ViewModels.Planning;

// specs/ease-of-use R2.1: how much planning a new change gets.
public enum PlanningLevel
{
    FullSpec,
    TaskList,
    JustDoIt,
}

// specs/ease-of-use R2.3, design §2: a word-count and verb heuristic, with no agent call (Non-goals).
// Short fixes and renames → Just do it (unless it isn't available); up to 60 words → Task list;
// anything longer, or nothing yet → Full spec.
public static partial class PlanningSuggester
{
    public const int JustDoItMaxWords = 25;

    public const int TaskListMaxWords = 60;

    public static PlanningLevel Suggest(string? description, bool justDoItAvailable)
    {
        var text = description?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return PlanningLevel.FullSpec;
        }

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (justDoItAvailable && words <= JustDoItMaxWords && LooksLikeAFix(text))
        {
            return PlanningLevel.JustDoIt;
        }

        return words <= TaskListMaxWords ? PlanningLevel.TaskList : PlanningLevel.FullSpec;
    }

    internal static bool LooksLikeAFix(string text) => FixPattern().IsMatch(text);

    // "fix", "fixes", "rename", "typo", "bump", "update the …", "change the … text".
    [GeneratedRegex(@"\b(fix(es|ed|ing)?|renam(e|es|ed|ing)|typos?|bump(s|ed|ing)?)\b|^update\b|\bupdate the\b|\bchange the\b.*\btext\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FixPattern();
}
