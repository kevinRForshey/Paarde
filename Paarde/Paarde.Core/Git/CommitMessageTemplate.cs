using System.Globalization;
using System.Text;

namespace Paarde.Core.Git;

// R6.4 / R6.5: the default commit message and branch name for a finished flow.
public static class CommitMessageTemplate
{
    public const string DefaultBranchPattern = "spec/{slug}";
    public const int SubjectLimit = 72;

    public static string Build(string? specTitle, IReadOnlyList<string> completedItems, int runCount)
    {
        var title = string.IsNullOrWhiteSpace(specTitle) ? "Implement spec changes" : $"Implement {specTitle.Trim()}";
        var subject = title.Length > SubjectLimit ? title[..(SubjectLimit - 1)].TrimEnd() + "…" : title;

        var body = new StringBuilder();
        if (completedItems.Count > 0)
        {
            body.AppendLine("Completed:");
            foreach (var item in completedItems.Take(30))
            {
                body.Append("- ").AppendLine(item.Trim());
            }

            if (completedItems.Count > 30)
            {
                body.AppendLine(CultureInfo.InvariantCulture, $"- …and {completedItems.Count - 30} more");
            }
        }

        if (runCount > 1)
        {
            if (body.Length > 0)
            {
                body.AppendLine();
            }

            body.AppendLine(CultureInfo.InvariantCulture, $"Implemented over {runCount} runs.");
        }

        return body.Length == 0 ? subject : $"{subject}\n\n{body.ToString().TrimEnd()}";
    }

    public static string BranchName(string? pattern, string? specName, DateOnly date, int runCount)
    {
        var effective = string.IsNullOrWhiteSpace(pattern) ? DefaultBranchPattern : pattern.Trim();
        return effective
            .Replace("{slug}", Slugify(specName), StringComparison.Ordinal)
            .Replace("{date}", date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{run}", runCount.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // Lowercase ASCII letters/digits, runs of anything else collapsed to one '-', at most 48 chars.
    public static string Slugify(string? text)
    {
        var builder = new StringBuilder();
        foreach (var c in (text ?? string.Empty).ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > 48)
        {
            slug = slug[..48].TrimEnd('-');
        }

        return slug.Length == 0 ? "changes" : slug;
    }
}
