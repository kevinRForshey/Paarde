using System.Text.RegularExpressions;

namespace Paarde.Core.Specs;

// specs/code-mode T19 (R9.2): the files "Edit code by hand" opens for a task - the ones trace.json
// records for it, otherwise the existing project files its text names in backticks. Full paths.
public static partial class TaskFileResolver
{
    public static IReadOnlyList<string> Resolve(string projectRoot, string taskId, string taskText, IReadOnlyList<TraceEntry> trace)
    {
        var traced = Existing(projectRoot, trace.Where(e => string.Equals(e.TaskId, taskId, StringComparison.OrdinalIgnoreCase)).Select(e => e.Path));
        return traced.Count > 0 ? traced : Existing(projectRoot, Backticked().Matches(taskText).Select(m => m.Groups[1].Value));
    }

    private static List<string> Existing(string root, IEnumerable<string> relativePaths)
    {
        var fullRoot = Path.GetFullPath(root);
        return relativePaths
            .Select(p => p.Trim())
            .Where(p => p.Length > 0 && !p.Contains('\n'))
            .Select(p => Path.GetFullPath(Path.Combine(fullRoot, p)))
            .Where(p => p.StartsWith(fullRoot, StringComparison.Ordinal) && File.Exists(p))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex Backticked();
}
