using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paarde.Core.Git;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Services;

// specs/spec-closed-loop R2.6, NFR-2: lists the project's files (git's tracked and unignored files,
// or a directory walk outside a repository), skips build output, dependencies, binary files and
// files over 1 MB, and scans the rest in parallel with one IdMentionScanner. The open spec's own
// folder is skipped: its documents define the IDs rather than mention them.
public sealed class IdMentionIndex(IGitService git, ILogger<IdMentionIndex>? logger = null) : IIdMentionIndex
{
    public const long MaxFileBytes = 1024 * 1024;

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", ".git" };

    private readonly ILogger<IdMentionIndex> _logger = logger ?? NullLogger<IdMentionIndex>.Instance;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _current;
    private int _running;

    public IReadOnlyList<IdMention> Mentions { get; private set; } = [];

    public bool IsScanning => Volatile.Read(ref _running) > 0;

    public event EventHandler? ScanCompleted;

    public async Task ScanAsync(string projectRoot, string specFolderPath, IReadOnlySet<string> ids, CancellationToken cancellationToken = default)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _current;
            _current = source;
        }

        previous?.Cancel();
        Interlocked.Increment(ref _running);
        try
        {
            var token = source.Token;
            var files = await git.ListFilesAsync(projectRoot, token).ConfigureAwait(false);
            var mentions = await Task.Run(() => Scan(projectRoot, specFolderPath, ids, files, token), token).ConfigureAwait(false);
            lock (_gate)
            {
                if (!ReferenceEquals(_current, source))
                {
                    return;
                }

                Mentions = mentions;
            }

            ScanCompleted?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer scan, or cancelled: the previous result stands.
        }
        finally
        {
            Interlocked.Decrement(ref _running);
            lock (_gate)
            {
                if (ReferenceEquals(_current, source))
                {
                    _current = null;
                }
            }

            source.Dispose();
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _current?.Cancel();
        }
    }

    private List<IdMention> Scan(string root, string specFolderPath, IReadOnlySet<string> ids, IReadOnlyList<string>? listed,
        CancellationToken token)
    {
        if (ids.Count == 0 || !Directory.Exists(root))
        {
            return [];
        }

        var scanner = IdMentionScanner.For(ids, Path.GetFileName(Path.TrimEndingDirectorySeparator(specFolderPath)));
        var specPrefix = Relative(root, specFolderPath).TrimEnd('/') + "/";
        var candidates = (listed ?? Walk(root, token))
            .Select(p => p.Replace('\\', '/'))
            .Where(p => !IsInSkippedFolder(p) && !p.StartsWith(specPrefix, StringComparison.OrdinalIgnoreCase));

        var found = new ConcurrentBag<IdMention>();
        Parallel.ForEach(candidates, new ParallelOptions { CancellationToken = token }, path =>
        {
            if (ReadText(Path.Combine(root, path)) is { } text)
            {
                foreach (var mention in scanner.Scan(path, text))
                {
                    found.Add(mention);
                }
            }
        });

        return [.. found.OrderBy(m => m.Path, StringComparer.Ordinal).ThenBy(m => m.Line).ThenBy(m => m.Id, SpecIdOrder.Comparer)];
    }

    // Outside a repository: every file under the root, not descending into skipped folders.
    private static IEnumerable<string> Walk(string root, CancellationToken token)
    {
        var pending = new Stack<string>([root]);
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var folder = pending.Pop();
            IEnumerable<string> files;
            IEnumerable<string> folders;
            try
            {
                files = Directory.EnumerateFiles(folder).ToList();
                folders = Directory.EnumerateDirectories(folder).Where(d => !SkippedFolders.Contains(Path.GetFileName(d))).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                yield return Relative(root, file);
            }

            foreach (var child in folders)
            {
                pending.Push(child);
            }
        }
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static bool IsInSkippedFolder(string relativePath)
    {
        var segments = relativePath.Split('/');
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (SkippedFolders.Contains(segments[i]))
            {
                return true;
            }
        }

        return false;
    }

    // Null for a file that's gone, unreadable, over 1 MB or binary (a NUL in its first 8 KB).
    private string? ReadText(string fullPath)
    {
        try
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists || info.Length > MaxFileBytes)
            {
                return null;
            }

            var text = File.ReadAllText(fullPath);
            return text.AsSpan(0, Math.Min(text.Length, 8192)).Contains('\0') ? null : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Skipped {Path} while scanning for spec IDs.", fullPath);
            return null;
        }
    }
}
