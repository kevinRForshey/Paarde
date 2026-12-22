using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Core.Services;

// In-memory, keyed by the proposal's relative FilePath - matches how FileApplyResult/
// ProposedFileChangeViewModel already identify a file elsewhere in the apply flow. Not
// thread-safe: like IPromptResultStore, every caller today is the UI thread driving
// ApplyOrchestrationService from a RelayCommand.
public class ApplyBackupStore : IApplyBackupStore
{
    private readonly Dictionary<string, string> _snapshots = new();
    private readonly Dictionary<string, GitIndexChange> _indexChanges = new();

    public void SnapshotIfAbsent(string filePath, string content)
    {
        if (!_snapshots.ContainsKey(filePath))
        {
            _snapshots[filePath] = content;
        }
    }

    public bool TryGetSnapshot(string filePath, out string content) =>
        _snapshots.TryGetValue(filePath, out content!);

    public IReadOnlyDictionary<string, string> AllSnapshots => _snapshots;

    public void RecordIndexChange(string filePath, GitIndexChange change) =>
        _indexChanges[filePath] = _indexChanges.TryGetValue(filePath, out var first)
            ? first with { After = change.After }
            : change;

    public void RecordIndexRestored(string filePath, GitIndexEntry entry)
    {
        if (_indexChanges.TryGetValue(filePath, out var change))
        {
            _indexChanges[filePath] = change with { After = entry };
        }
    }

    public IReadOnlyDictionary<string, GitIndexChange> IndexChanges => _indexChanges;
}
