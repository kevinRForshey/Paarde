using System.Collections.ObjectModel;

namespace Paarde.Presentation.Contracts.Services;

// specs/passenger-style-shell R1.3.2: the recent-projects list, shared by the toolbar's project menu
// and the Project step so both show the same folders.
public interface IRecentProjects
{
    // Newest first, existing folders only, at most six.
    ObservableCollection<string> Items { get; }

    // Re-reads the list (the prompt panel's recent folders, then folders past runs used).
    void Refresh();

    // Makes path the open project.
    Task OpenAsync(string path);

    // Asks for a folder and opens it; false when the picker was cancelled.
    Task<bool> PickAndOpenAsync();
}
