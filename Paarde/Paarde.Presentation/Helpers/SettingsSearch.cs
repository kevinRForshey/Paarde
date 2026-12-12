namespace Paarde.Presentation.Helpers;

// specs/ease-of-use R7.3: does a Settings section match the search box? The view collects each
// section's keywords (its header and label text); this decides. Every word typed must appear
// somewhere in the keywords, ignoring case, so "api key" finds the Anthropic API section.
public static class SettingsSearch
{
    public static bool Matches(string? keywords, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        if (string.IsNullOrEmpty(keywords))
        {
            return false;
        }

        return query
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => keywords.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
