namespace Paarde.Presentation.ViewModels.SpecTodo;

// Path comparisons for the ToDo page. Paths come from pickers, settings and file watchers, so
// they're normalized (full path, no trailing separator) before being compared; Windows compares
// case-insensitively.
internal static class SpecPaths
{
    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // True when path is folder itself or anywhere below it.
    public static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var relative = Path.GetRelativePath(Normalize(folder), Normalize(path));
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    // Two blank paths are the same (nothing open); a blank and a non-blank path are not.
    public static bool Same(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(b);
        }

        return string.Equals(
            Normalize(a),
            Normalize(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    // Relative to folder, with '/' separators, when path is inside it; otherwise path unchanged.
    public static string Display(string path, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return path;
        }

        var relative = Path.GetRelativePath(folder, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? path
            : relative.Replace('\\', '/');
    }
}
