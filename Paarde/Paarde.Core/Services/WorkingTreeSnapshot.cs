using System.Diagnostics;
using System.Globalization;
using System.Text;

using Paarde.Core.Contracts.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Core.Services;

// specs/code-mode T19, design §7 "Snapshot". In a git repo, `git stash create` records the working
// tree as a commit object (an empty answer, a clean tree, means HEAD); `git diff --numstat` against
// it lists changed tracked files, and new untracked files count as all lines added. The ref is
// "git:<sha>@<ticks>" or, outside git, "time:<ticks>".
// Deviation from the design's non-git fallback (hashing files saved through the editor): outside git,
// or when the commit is gone (gc), the files written since the start are what changed, counted as
// all lines added. It needs no hook into every save path and gives the same file list.
public sealed class WorkingTreeSnapshot(TimeProvider? time = null, ILogger<WorkingTreeSnapshot>? logger = null) : IWorkingTreeSnapshot
{
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase) { ".git", "bin", "obj", "node_modules", ".vs", ".idea" };

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ILogger<WorkingTreeSnapshot> _logger = logger ?? NullLogger<WorkingTreeSnapshot>.Instance;

    public string Create(string projectRoot)
    {
        var ticks = _time.GetUtcNow().UtcTicks.ToString(CultureInfo.InvariantCulture);
        if (Git(projectRoot, out var stash, "stash", "create"))
        {
            var sha = stash.Trim();
            if (sha.Length == 0 && Git(projectRoot, out var head, "rev-parse", "HEAD"))
            {
                sha = head.Trim();
            }

            if (sha.Length > 0)
            {
                return $"git:{sha}@{ticks}";
            }
        }

        return $"time:{ticks}";
    }

    public IReadOnlyList<ChangedFile> ChangedSince(string projectRoot, string snapshotRef)
    {
        var (sha, since) = Parse(snapshotRef);
        if (sha is not null && CommitExists(projectRoot, sha) && Git(projectRoot, out var numstat, "diff", "--numstat", sha, "--"))
        {
            var changed = numstat.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.TrimEnd('\r').Split('\t'))
                .Where(parts => parts.Length >= 3)
                .Select(parts => new ChangedFile(parts[2], Count(parts[0]), Count(parts[1])))
                .ToList();
            if (Git(projectRoot, out var untracked, "ls-files", "--others", "--exclude-standard"))
            {
                // Untracked files aren't in the stash commit; only the ones written since count.
                changed.AddRange(untracked.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.TrimEnd('\r'))
                    .Where(p => WrittenSince(Path.Combine(projectRoot, p), since))
                    .Select(p => new ChangedFile(p, LineCount(Path.Combine(projectRoot, p)), 0)));
            }

            return [.. changed.OrderBy(c => c.Path, StringComparer.Ordinal)];
        }

        return WrittenFiles(projectRoot, since);
    }

    public string? ReadBefore(string projectRoot, string snapshotRef, string relativePath)
    {
        var (sha, _) = Parse(snapshotRef);
        return sha is not null && Git(projectRoot, out var content, "show", $"{sha}:{relativePath.Replace('\\', '/')}") ? content : null;
    }

    private static (string? Sha, DateTime Since) Parse(string snapshotRef)
    {
        var at = snapshotRef.LastIndexOf('@');
        string? sha = null;
        string ticksText;
        if (snapshotRef.StartsWith("git:", StringComparison.Ordinal) && at > 4)
        {
            sha = snapshotRef[4..at];
            ticksText = snapshotRef[(at + 1)..];
        }
        else
        {
            ticksText = snapshotRef.StartsWith("time:", StringComparison.Ordinal) ? snapshotRef[5..] : string.Empty;
        }

        var ticks = long.TryParse(ticksText, NumberStyles.None, CultureInfo.InvariantCulture, out var t) ? t : 0;
        return (sha, new DateTime(Math.Clamp(ticks, 0, DateTime.MaxValue.Ticks), DateTimeKind.Utc));
    }

    private bool CommitExists(string root, string sha) => Git(root, out _, "cat-file", "-e", sha + "^{commit}");

    private static int Count(string number) => int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // File times come from the kernel's coarse clock, which can lag the start time by a few ms.
    private static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(2);

    private static bool WrittenSince(string path, DateTime since) => File.Exists(path) && File.GetLastWriteTimeUtc(path) >= since - ClockSlack;

    private static int LineCount(string path)
    {
        try
        {
            var text = File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd('\n');
            return text.Length == 0 ? 0 : text.Count(c => c == '\n') + 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static IReadOnlyList<ChangedFile> WrittenFiles(string root, DateTime since)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        var found = new List<ChangedFile>();
        var pending = new Stack<string>([root]);
        while (pending.TryPop(out var folder))
        {
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(folder))
                {
                    if (!SkippedFolders.Contains(Path.GetFileName(sub)))
                    {
                        pending.Push(sub);
                    }
                }

                found.AddRange(Directory.EnumerateFiles(folder)
                    .Where(f => WrittenSince(f, since))
                    .Select(f => new ChangedFile(Path.GetRelativePath(root, f).Replace('\\', '/'), LineCount(f), 0)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // An unreadable folder is skipped.
            }
        }

        return [.. found.OrderBy(c => c.Path, StringComparer.Ordinal)];
    }

    private bool Git(string root, out string output, params string[] arguments)
    {
        output = string.Empty;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return false;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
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

            var stderr = process.StandardError.ReadToEndAsync();
            output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            _ = stderr.Result;
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            _logger.LogDebug(ex, "git {Arguments} failed in {Root}.", string.Join(' ', arguments), root);
            return false;
        }
    }
}
