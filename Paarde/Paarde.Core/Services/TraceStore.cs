using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.Specs;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Core.Services;

// specs/spec-closed-loop R2.1, R2.2: writes an entry per task and applied file to the spec's
// trace.json. The tasks are the ones the run was launched for plus any the agent reports done
// (IPromptResultStore.TargetTasks and CompletedTasks). A failed write is logged and never stops
// the apply.
public sealed class TraceStore(IPromptResultStore results, TimeProvider? time = null, ILogger<TraceStore>? logger = null) : ITraceStore
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ILogger<TraceStore> _logger = logger ?? NullLogger<TraceStore>.Instance;
    private readonly Stack<(string ApplyId, string? SpecFolder)> _applies = new();
    private readonly Lock _gate = new();

    public event EventHandler<string>? Changed;

    public bool IsTracing => results.TargetSpecFolder is not null && Tasks().Count > 0;

    public void RecordApply(IReadOnlyList<TracedFile> files)
    {
        var applyId = Guid.NewGuid().ToString("N")[..12];
        var folder = IsTracing && files.Count > 0 ? results.TargetSpecFolder : null;
        lock (_gate)
        {
            _applies.Push((applyId, folder));
        }

        if (folder is null)
        {
            return;
        }

        var at = _time.GetUtcNow();
        var entries = (from task in Tasks()
                       from file in files
                       let counts = CountChanges(file)
                       select new TraceEntry(task, TraceFile.NormalizePath(file.Path), counts.Added, counts.Removed, at, applyId)).ToList();
        Update(folder, existing => [.. existing, .. entries]);
    }

    public void RecordUntracedApply()
    {
        lock (_gate)
        {
            _applies.Push((Guid.NewGuid().ToString("N")[..12], null));
        }
    }

    public void RecordManual(string specFolder, string taskId, IReadOnlyList<ChangedFile> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        var applyId = "manual-" + Guid.NewGuid().ToString("N")[..12];
        var at = _time.GetUtcNow();
        var entries = files.Select(f => new TraceEntry(taskId, TraceFile.NormalizePath(f.Path), f.Added, f.Removed, at, applyId)).ToList();
        Update(specFolder, existing => [.. existing, .. entries]);
    }

    public void RemoveLastApply()
    {
        (string ApplyId, string? SpecFolder) last;
        lock (_gate)
        {
            if (!_applies.TryPop(out last))
            {
                return;
            }
        }

        if (last.SpecFolder is { } folder)
        {
            Update(folder, existing => existing.Where(e => e.ApplyId != last.ApplyId).ToList());
        }
    }

    public void RemoveSessionApplies()
    {
        List<(string ApplyId, string? SpecFolder)> all;
        lock (_gate)
        {
            all = [.. _applies];
            _applies.Clear();
        }

        foreach (var group in all.Where(a => a.SpecFolder is not null).GroupBy(a => a.SpecFolder!, StringComparer.Ordinal))
        {
            var ids = group.Select(a => a.ApplyId).ToHashSet(StringComparer.Ordinal);
            Update(group.Key, existing => existing.Where(e => !ids.Contains(e.ApplyId)).ToList());
        }
    }

    // Distinct, in the order given: the launched tasks first, then the ones the agent reported.
    private List<string> Tasks() =>
        results.TargetTasks.Concat(results.CompletedTasks)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Lines as a reader counts them: a final newline doesn't start another line, and an empty file
    // has none.
    private static (int Added, int Removed) CountChanges(TracedFile file)
    {
        var before = Trimmed(file.Before);
        var after = Trimmed(file.After);
        if (before.Length == 0 || after.Length == 0)
        {
            return (LineCount(after), LineCount(before));
        }

        var diff = DiffBuilder.BuildLineDiff(before, after);
        return (diff.Count(l => l.Kind == DiffLineKind.Added), diff.Count(l => l.Kind == DiffLineKind.Removed));
    }

    private static string Trimmed(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n');

    private static int LineCount(string trimmed) => trimmed.Length == 0 ? 0 : trimmed.Count(c => c == '\n') + 1;

    private void Update(string folder, Func<IReadOnlyList<TraceEntry>, IReadOnlyList<TraceEntry>> change)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            var before = TraceFile.Read(folder);
            var after = change(before);
            if (after.Count == before.Count && after.SequenceEqual(before))
            {
                return;
            }

            TraceFile.Write(folder, after);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't update {File} in {Folder}.", TraceFile.FileName, folder);
            return;
        }

        Changed?.Invoke(this, folder);
    }
}
