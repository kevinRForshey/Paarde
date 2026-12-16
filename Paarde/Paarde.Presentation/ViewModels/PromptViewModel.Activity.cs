using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Models;
using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.ViewModels;

// specs/ease-of-use R6: what the agent is doing right now, and what each run cost.
public partial class PromptViewModel
{
    public const string StartingActivity = "Starting the agent…";

    // R6.1: the latest tool call as one line ("Reading src/Todo.cs", "Editing 2 files").
    [ObservableProperty]
    private string latestActivity = StartingActivity;

    // R6.3: every finished run (success or not), with whatever usage the runner reported, for the
    // cost ledger. Raised on the run's own (UI) thread.
    public event EventHandler<LlmRunResult>? RunFinished;

    private void OnToolActivityChanged()
    {
        OnPropertyChanged(nameof(HasToolActivity));
        LatestActivity = ToolActivityLog.Count == 0
            ? StartingActivity
            : ToolActivityFormatter.Latest(ToolActivityLog, WorkingDirectoryPath);
    }

    private void ReportRunFinished(LlmRunResult result) => RunFinished?.Invoke(this, result);
}
