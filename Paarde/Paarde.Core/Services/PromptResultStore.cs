using System.Collections.ObjectModel;

using Paarde.Core.Contracts.Services;
using Paarde.Core.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paarde.Core.Services;

// In-memory hand-off between PromptView (produces results) and the Assistant panel's Review tab
// (TutorialViewModel, which displays them). Both
// consuming view models are transient, so this singleton is what lets the parsed results survive navigation
// between pages. Tutorial/WorkingDirectoryPath are ObservableObject properties and Files is a fixed
// ObservableCollection instance mutated in place (not reassigned) on SetResult, so anything subscribed to
// PropertyChanged/CollectionChanged - not just a page re-reading the store from OnNavigatedTo - sees a new
// prompt result as soon as it lands.
public partial class PromptResultStore : ObservableObject, IPromptResultStore
{
    [ObservableProperty]
    private string tutorial = string.Empty;

    [ObservableProperty]
    private string workingDirectoryPath = string.Empty;

    [ObservableProperty]
    private string? sessionId;

    public ObservableCollection<ProposedFileChangeViewModel> Files { get; } = new();

    [ObservableProperty]
    private IReadOnlyList<string> completedTasks = [];

    [ObservableProperty]
    private BuildTarget? target;

    public void SetResult(string tutorial, IReadOnlyList<ProposedFileChangeViewModel> files, string workingDirectoryPath, string? sessionId = null,
        IReadOnlyList<string>? completedTasks = null, BuildTarget? target = null)
    {
        CompletedTasks = completedTasks ?? [];
        Target = target;
        WorkingDirectoryPath = workingDirectoryPath;
        SessionId = sessionId ?? SessionId;

        Files.Clear();
        foreach (var file in files)
        {
            Files.Add(file);
        }

        // Last: TutorialViewModel reloads its file list when Tutorial changes, so the files must
        // already be the new run's by then.
        Tutorial = tutorial;
    }
}
