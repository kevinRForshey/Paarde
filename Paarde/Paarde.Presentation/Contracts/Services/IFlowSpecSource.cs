using Paarde.Core.Specs;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Contracts.Services;

// Epic 35: what the Test and Git steps need from the open spec (implemented by SpecTodoViewModel).
public interface IFlowSpecSource
{
    string? OpenSpecPath { get; }

    string? OpenSpecDisplayName { get; }

    IReadOnlyList<string> GetOpenItemTitles();

    IReadOnlyList<string> GetDoneItemTitles();

    // specs/sdd-workflow T20: the gate, the open tasks with IDs, and the requirements and design.
    // Null when no spec is open.
    SpecBuildContext? GetBuildContext();

    // specs/sdd-workflow T21 (R6.3): the open tasks the agent's completedTasks IDs name, in the
    // order reported. Unknown IDs and tasks already done are left out.
    IReadOnlyList<BuildTask> ResolveTasks(IReadOnlyList<string> ids);

    // R6.4: ticks the tasks with these IDs and saves the task list. Returns how many were ticked.
    Task<int> MarkTasksDoneAsync(IReadOnlyList<string> ids);

    // specs/ease-of-use R3.3: the mirror of MarkTasksDoneAsync, for Undo. Unticks the done tasks with
    // these IDs and saves; returns how many were unticked.
    Task<int> MarkTasksOpenAsync(IReadOnlyList<string> ids);

    // specs/spec-closed-loop R3.4, R3.7: unticks each done task named and adds its dated note under
    // it, in one save. Tasks that aren't done are left alone. Returns how many were reopened.
    Task<int> ReopenTasksAsync(IReadOnlyDictionary<string, string> notesById);
}

public static class FlowSpecSourceExtensions
{
    // The open tasks with their IDs; without a build context, the open titles without IDs.
    public static IReadOnlyList<BuildTask> GetOpenTasks(this IFlowSpecSource spec) =>
        spec.GetBuildContext()?.OpenTasks
        ?? spec.GetOpenItemTitles().Select(t => new BuildTask(string.Empty, t, [])).ToList();
}

// Epic 35: prefills Compose (implemented by PromptViewModel).
public interface IPromptLauncher
{
    void LoadLaunchRequest(PromptLaunchRequest request);
}
