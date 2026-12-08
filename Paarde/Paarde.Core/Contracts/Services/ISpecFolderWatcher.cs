namespace Paarde.Core.Contracts.Services;

// specs/sdd-workflow T9: watches a spec folder so phase documents and spec.json edited outside
// Paarde (Explorer, another editor, git) re-evaluate the gate. Changed is raised once per burst of
// file events (debounced), on a background thread.
public interface ISpecFolderWatcher : IDisposable
{
    event Action? Changed;

    // Starts watching folderPath, replacing any previous watch. A missing folder is not watched.
    void Watch(string folderPath);

    void Stop();
}
