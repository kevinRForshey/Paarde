namespace Paarde.Presentation.Helpers;

// specs/ease-of-use R6.1: the agent's latest tool call as one short line for the run status
// ("Reading src/Todo.cs", "Editing 2 files"). Works on ToolActivityDescriber's strings
// ("Reading `/abs/path`"), so it needs nothing from the runner.
public static class ToolActivityFormatter
{
    public const int MaxTargetLength = 60;

    // Verbs whose targets are files, so a run of them collapses to "Editing 2 files".
    private static readonly string[] FileVerbs = ["Reading", "Editing", "Writing"];

    public static string Latest(IReadOnlyList<string> log, string? workingDirectory)
    {
        if (log.Count == 0)
        {
            return string.Empty;
        }

        var (verb, _) = Split(log[^1]);
        if (Array.IndexOf(FileVerbs, verb) >= 0)
        {
            var files = new HashSet<string>(StringComparer.Ordinal);
            for (var i = log.Count - 1; i >= 0 && Split(log[i]).Verb == verb; i--)
            {
                files.Add(Split(log[i]).Target);
            }

            if (files.Count > 1)
            {
                return $"{verb} {files.Count} files";
            }
        }

        return Short(log[^1], workingDirectory);
    }

    public static string Short(string description, string? workingDirectory)
    {
        var (verb, target) = Split(description);
        if (target.Length == 0)
        {
            return verb;
        }

        target = Relative(target, workingDirectory);
        if (target.Length > MaxTargetLength)
        {
            target = target[..(MaxTargetLength - 1)] + "…";
        }

        return $"{verb} {target}";
    }

    private static (string Verb, string Target) Split(string description)
    {
        var tick = description.IndexOf('`');
        if (tick < 0)
        {
            return (description.Trim(), string.Empty);
        }

        var verb = description[..tick].Trim();
        var target = description[(tick + 1)..].TrimEnd().TrimEnd('`');
        return (verb, target.ReplaceLineEndings(" ").Trim());
    }

    private static string Relative(string path, string? workingDirectory)
    {
        if (string.IsNullOrWhiteSpace(workingDirectory))
        {
            return path;
        }

        var root = workingDirectory.TrimEnd('/', '\\');
        if (path.Length > root.Length + 1 && path.StartsWith(root, StringComparison.Ordinal) && path[root.Length] is '/' or '\\')
        {
            return path[(root.Length + 1)..].Replace('\\', '/');
        }

        return path;
    }
}
