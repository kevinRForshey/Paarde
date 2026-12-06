using System.Text;

namespace Paarde.Presentation.Services;

// Epic 35: the prompts the flow prefills on Compose. Prefilled only, never auto-run: the user
// always presses Run themselves.
public static class FlowPrompts
{
    private const int MaxListedItems = 25;

    public static string Implement(string? specPath, string workingDirectoryPath, IReadOnlyList<string> openItems)
    {
        var builder = new StringBuilder();
        builder.Append("Implement the open items in the spec ").Append(Relative(specPath, workingDirectoryPath)).AppendLine(".");
        AppendItems(builder, "Open items:", openItems);
        builder.AppendLine();
        builder.AppendLine("Read the spec's requirements and design documents in the same folder for context. Keep the changes focused on these items.");
        return builder.ToString().TrimEnd();
    }

    public static string Fix(string? specPath, string workingDirectoryPath, IReadOnlyList<(string Name, string Excerpt)> failures, IReadOnlyList<string> openItems)
    {
        var builder = new StringBuilder();
        builder.AppendLine("The last change didn't pass its checks. Fix the failures below.");
        if (!string.IsNullOrEmpty(specPath))
        {
            builder.Append("The work follows the spec ").Append(Relative(specPath, workingDirectoryPath)).AppendLine(".");
        }

        foreach (var (name, excerpt) in failures)
        {
            builder.AppendLine();
            builder.Append("Check failed: ").AppendLine(name);
            builder.AppendLine("```");
            builder.AppendLine(excerpt.Length == 0 ? "(no output)" : excerpt);
            builder.AppendLine("```");
        }

        if (openItems.Count > 0)
        {
            builder.AppendLine();
            AppendItems(builder, "Spec items that are still open:", openItems);
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendItems(StringBuilder builder, string heading, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        builder.AppendLine(heading);
        foreach (var item in items.Take(MaxListedItems))
        {
            builder.Append("- ").AppendLine(item);
        }

        if (items.Count > MaxListedItems)
        {
            builder.Append("- …and ").Append(items.Count - MaxListedItems).AppendLine(" more");
        }
    }

    private static string Relative(string? path, string workingDirectoryPath)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "(none open)";
        }

        try
        {
            return string.IsNullOrEmpty(workingDirectoryPath) ? path : Path.GetRelativePath(workingDirectoryPath, path).Replace('\\', '/');
        }
        catch (ArgumentException)
        {
            return path;
        }
    }
}
