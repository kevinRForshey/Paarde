namespace Paarde.Core.Helpers;

// specs/spec-todo R2.1: finds the Markdown specs in a working directory - the well-known root
// files, plus every *.md under specs/ and .kiro/specs/ - skipping .gitignore'd paths. Returns
// absolute paths: tasks.md files under a specs folder first, then other specs files, then root
// files, each group by relative path.
public static class SpecFileDiscovery
{
    public const int MaxResults = 500;

    public const int MaxDepth = 6;

    private static readonly string[] RootNames = ["SPEC.md", "ROADMAP.md", "TODO.md", "TASKS.md", "PLAN.md"];

    private static readonly string[] SpecFolders = ["specs", Path.Combine(".kiro", "specs")];

    public static IReadOnlyList<string> Discover(string workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
        {
            return [];
        }

        var found = new List<(int Rank, string Relative, string Full)>();

        foreach (var folder in SpecFolders)
        {
            var full = Path.Combine(workingDirectory, folder);
            if (Directory.Exists(full) && !IsIgnored(workingDirectory, full))
            {
                Walk(workingDirectory, full, 1, found);
            }
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(workingDirectory, "*.md"))
            {
                var name = Path.GetFileName(file);
                if (RootNames.Any(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase)) &&
                    !IsIgnored(workingDirectory, file))
                {
                    found.Add((2, Relative(workingDirectory, file), file));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable root just yields fewer results.
        }

        return found
            .OrderBy(f => f.Rank)
            .ThenBy(f => f.Relative, StringComparer.OrdinalIgnoreCase)
            .Take(MaxResults)
            .Select(f => f.Full)
            .ToList();
    }

    private static void Walk(string root, string directory, int depth, List<(int, string, string)> found)
    {
        if (found.Count >= MaxResults * 2)
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.md"))
            {
                if (!IsIgnored(root, file))
                {
                    var rank = string.Equals(Path.GetFileName(file), "tasks.md", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                    found.Add((rank, Relative(root, file), file));
                }
            }

            if (depth >= MaxDepth)
            {
                return;
            }

            foreach (var sub in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith('.') || IsIgnored(root, sub))
                {
                    continue;
                }

                Walk(root, sub, depth + 1, found);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Skip unreadable directories.
        }
    }

    private static bool IsIgnored(string root, string fullPath) => GitIgnoreMatcher.IsIgnored(root, Relative(root, fullPath));

    private static string Relative(string root, string fullPath) =>
        Path.GetRelativePath(root, fullPath).Replace(Path.DirectorySeparatorChar, '/');
}
