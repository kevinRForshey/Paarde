namespace Paarde.Core.Helpers;

// Canonicalizes a tutorial-relative file path against the project's working directory and rejects
// anything that escapes the project boundary (path traversal, or an absolute/rooted LLM-supplied
// path) - extracted from FileChangeApplyService so ApplyOrchestrationService's pre-write conflict
// check can resolve the same path the write itself will use, rather than reading a file outside the
// project root before the write-time check would have caught it.
//
// The boundary is the git repository that contains the working directory, or the working directory
// itself when it isn't inside one. Selecting a subfolder of a repository (e.g. one project of a
// multi-project solution) is common, and Claude then legitimately proposes `../Sibling/File.cs`
// edits; rejecting those made every such apply report "Applied 0 file(s)". Escaping the repository
// is still refused, and `.git/` internals stay behind ProtectedPathChecker's confirm.
public static class FilePathContainment
{
    public static string Resolve(string workingDirectoryPath, string relativeFilePath)
    {
        if (string.IsNullOrWhiteSpace(workingDirectoryPath))
        {
            throw new InvalidOperationException("A project location must be selected before applying changes.");
        }

        var root = Path.GetFullPath(workingDirectoryPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativeFilePath));
        var boundary = FindRepositoryRoot(root) ?? root;
        var boundaryWithSeparator = boundary.EndsWith(Path.DirectorySeparatorChar)
            ? boundary
            : boundary + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(boundaryWithSeparator, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Refusing to write outside the project folder: '{relativeFilePath}' resolves to '{fullPath}'.");
        }

        return fullPath;
    }

    // Nearest ancestor (or self) holding a `.git` entry - a directory for a normal clone, a file for
    // a worktree or submodule. Checked on disk rather than via `git rev-parse` so the containment
    // check never spawns a process and works when git isn't installed.
    private static string? FindRepositoryRoot(string directory)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            var gitEntry = Path.Combine(current.FullName, ".git");

            if (Directory.Exists(gitEntry) || File.Exists(gitEntry))
            {
                return Path.TrimEndingDirectorySeparator(current.FullName);
            }
        }

        return null;
    }
}
