using System.Diagnostics;
using System.Text;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Core.Services;

// Detects whether workingDirectoryPath sits inside a git working tree and, if so, which files are
// currently dirty there, and stages files after a successful apply - both by
// shelling out to the git CLI rather than taking a LibGit2Sharp-style native dependency, matching
// the ClaudeCliRunner convention of treating an external CLI as the source of truth. Any failure to
// run git at all (not installed, directory missing, not a repository) is treated the same as "not a
// repository": this is an informational warning, not a security boundary, so it fails open rather
// than blocking an apply.
public class GitStatusService : IGitStatusService
{
    // Optional and defaulted to a no-op so every existing `new GitStatusService()` call
    // site (production DI registration, every test) keeps compiling unchanged - only the Avalonia
    // host, which actually configures a logging provider, needs to pass a real one.
    private readonly ILogger<GitStatusService> _logger;

    public GitStatusService(ILogger<GitStatusService>? logger = null)
    {
        _logger = logger ?? NullLogger<GitStatusService>.Instance;
    }

    public GitStatus GetStatus(string workingDirectoryPath)
    {
        if (string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return GitStatus.NotARepository;
        }

        if (!TryRunGit(workingDirectoryPath, out var output))
        {
            return GitStatus.NotARepository;
        }

        var dirtyFiles = output
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 3)
            .Select(ParsePorcelainPath)
            .ToList();

        // A failed branch lookup never blocks the dirty-file result above - same fail-open
        // posture as the rest of this class - it just leaves BranchName null.
        var branchName = RunGit(workingDirectoryPath, new List<string> { "branch", "--show-current" }, out var branchOutput, "run `git branch --show-current`")
            ? branchOutput.Trim()
            : string.Empty;

        return new GitStatus(IsRepository: true, BranchName: string.IsNullOrEmpty(branchName) ? null : branchName, DirtyFiles: dirtyFiles);
    }

    // Each porcelain line is "XY <path>", or "XY <path> -> <newPath>" for a rename; the path starts
    // after the two status characters and the space that follows them. git always reports the path
    // relative to the process's working directory (set below to workingDirectoryPath) using forward
    // slashes, the same convention ProposedFileChangeViewModel.FilePath already uses.
    private static string ParsePorcelainPath(string porcelainLine)
    {
        var path = porcelainLine[3..];
        var arrowIndex = path.IndexOf(" -> ", StringComparison.Ordinal);

        return arrowIndex >= 0 ? path[(arrowIndex + 4)..] : path;
    }

    public bool StageFiles(string workingDirectoryPath, IReadOnlyList<string> relativeFilePaths)
    {
        if (relativeFilePaths.Count == 0 || string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return false;
        }

        // "--" stops option parsing, so a path that happens to start with "-" (unlikely, but an
        // LLM-supplied relative path isn't trustworthy by construction elsewhere in this codebase)
        // is never misread as a flag.
        // --literal-pathspecs so a name with *, ? or [ stages only itself, never a glob's matches.
        var arguments = new List<string> { "--literal-pathspecs", "add", "--" };
        arguments.AddRange(relativeFilePaths);

        return RunGit(workingDirectoryPath, arguments, out _, "stage files");
    }

    public IReadOnlyDictionary<string, GitIndexEntry>? ReadIndexEntries(string workingDirectoryPath, IReadOnlyList<string> relativeFilePaths)
    {
        if (relativeFilePaths.Count == 0 || string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return null;
        }

        if (!RunGit(workingDirectoryPath, new List<string> { "rev-parse", "--show-prefix" }, out var prefixOutput, "read the repository prefix"))
        {
            return null;
        }

        var prefix = prefixOutput.Trim();
        var entries = new Dictionary<string, GitIndexEntry>(StringComparer.Ordinal);

        foreach (var path in relativeFilePaths)
        {
            if (ReadIndexEntry(workingDirectoryPath, prefix, path) is { } entry)
            {
                entries[path] = entry;
            }
        }

        return entries;
    }

    // One `ls-files` per path, so every record that comes back belongs to that path and nothing
    // depends on matching git's spelling against the proposal's ("./a.txt", "src//a.txt").
    // --literal-pathspecs so *, ? and [ name only themselves; -z so git doesn't quote names.
    private GitIndexEntry? ReadIndexEntry(string workingDirectoryPath, string prefix, string relativeFilePath)
    {
        string canonical;

        try
        {
            var root = Path.GetFullPath(workingDirectoryPath);
            canonical = Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(root, relativeFilePath.TrimStart('/', '\\')))).Replace('\\', '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (canonical == "." || canonical == ".." || canonical.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(canonical))
        {
            return null;
        }

        var arguments = new List<string> { "--literal-pathspecs", "ls-files", "--stage", "--full-name", "-z", "--", canonical };

        if (!RunGit(workingDirectoryPath, arguments, out var output, "read an index entry"))
        {
            return null;
        }

        var repoPath = prefix + canonical;
        var records = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

        if (records.Length == 0)
        {
            return GitIndexEntry.NotInIndex(repoPath);
        }

        // Each record is "<mode> <object> <stage>\t<path>". Anything but exactly one stage-0 record
        // for this very path (a merge conflict's stages 1-3, a case-insensitive match under another
        // spelling) has no single entry Paarde could safely put back.
        if (records.Length != 1)
        {
            return null;
        }

        var tab = records[0].IndexOf('\t');
        var fields = tab > 0 ? records[0][..tab].Split(' ') : [];

        return fields.Length == 3 && fields[2] == "0" && string.Equals(records[0][(tab + 1)..], repoPath, StringComparison.Ordinal)
            ? new GitIndexEntry(repoPath, fields[0], fields[1])
            : null;
    }

    public bool RestoreIndexEntries(string workingDirectoryPath, IReadOnlyCollection<GitIndexEntry> entries)
    {
        if (entries.Count == 0 || string.IsNullOrWhiteSpace(workingDirectoryPath) || !Directory.Exists(workingDirectoryPath))
        {
            return false;
        }

        // RepoPath is relative to the repository root, so run update-index from there: its plain
        // paths are relative to the current directory, its --cacheinfo paths to the root.
        if (!RunGit(workingDirectoryPath, new List<string> { "rev-parse", "--show-toplevel" }, out var topLevelOutput, "find the repository root"))
        {
            return false;
        }

        var topLevel = topLevelOutput.Trim();
        var restored = true;
        var toRemove = entries.Where(e => !e.IsInIndex).Select(e => e.RepoPath).ToList();
        var toRepoint = entries.Where(e => e.IsInIndex).ToList();

        if (toRemove.Count > 0)
        {
            var arguments = new List<string> { "update-index", "--force-remove", "--" };
            arguments.AddRange(toRemove);
            restored &= RunGit(topLevel, arguments, out _, "remove index entries");
        }

        if (toRepoint.Count > 0)
        {
            var arguments = new List<string> { "update-index", "--add" };

            foreach (var entry in toRepoint)
            {
                arguments.Add("--cacheinfo");
                arguments.Add($"{entry.Mode},{entry.ObjectId},{entry.RepoPath}");
            }

            restored &= RunGit(topLevel, arguments, out _, "restore index entries");
        }

        return restored;
    }

    private bool TryRunGit(string workingDirectoryPath, out string output) =>
        RunGit(workingDirectoryPath, new List<string> { "status", "--porcelain" }, out output, "run `git status --porcelain`");

    private bool RunGit(string workingDirectoryPath, IReadOnlyList<string> arguments, out string output, string actionDescription)
    {
        output = string.Empty;

        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workingDirectoryPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);

            if (process is null)
            {
                return false;
            }

            output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            // git isn't on PATH, or the OS refused to start it - treated the same as "not a
            // repository" (see class remarks), but still worth a line in the log file since it's
            // otherwise silent.
            _logger.LogWarning(ex, "Failed to {Action} in {WorkingDirectory}; treating as not a git repository.", actionDescription, workingDirectoryPath);
            return false;
        }
    }
}
