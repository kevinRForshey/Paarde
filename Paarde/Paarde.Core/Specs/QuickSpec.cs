using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// specs/quick-run R2, R3: the files behind a Quick run. The plan is a quick spec (tasks.md only,
// R2.9 of sdd-workflow) whose Tasks phase is approved as it's written, and each task is ticked in
// tasks.md once its changes are on disk, the same way the Build step ticks them.
public static class QuickSpec
{
    // Writes specs/<name>/tasks.md and a spec.json that marks the spec Quick with its task list
    // approved, so the gate lets it be built (and the Spec step shows it as approved, not draft).
    // R7.3: unapproved, it's a draft quick spec the user reviews on the Spec step first.
    public static SpecFolder Save(string tasksPath, string tasksText, bool approved = true)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(tasksPath))!;
        Directory.CreateDirectory(folder);
        File.WriteAllText(tasksPath, tasksText);

        var status = new SpecStatus { Kind = SpecKind.Quick };
        if (approved)
        {
            status.SetApproval(SpecPhase.Tasks, new PhaseApproval(DateTimeOffset.Now, SpecContentHash.ComputeFor(SpecPhase.Tasks, tasksText)));
        }

        SpecStatusFile.Write(folder, status);
        return SpecFolder.ForFolder(folder, tasksPath: tasksPath);
    }

    // The open tasks in tasks.md, in document order, with their IDs.
    public static IReadOnlyList<BuildTask> OpenTasks(string tasksPath) => OpenTasksIn(File.ReadAllText(tasksPath));

    // The open tasks in a task list's text, before it's saved.
    public static IReadOnlyList<BuildTask> OpenTasksIn(string tasksText) =>
        SpecBuildContext.TasksOf(SpecParser.Parse(tasksText));

    // Ticks the open task with this ID (and its sub-items) and saves tasks.md. False when there's no
    // open task with that ID, so the caller can stop instead of building the same task again.
    public static bool MarkDone(string tasksPath, string taskId)
    {
        var document = SpecParser.Parse(File.ReadAllText(tasksPath));
        var task = TaskIdAssigner.Assign(document).Open.FirstOrDefault(t => t.Id == taskId);
        if (task is null || !new SpecEditor(document).SetChecked(task.Item, true))
        {
            return false;
        }

        File.WriteAllText(tasksPath, SpecSerializer.Serialize(document));
        return true;
    }

    // specs/ease-of-use R3.3: unticks the done tasks with these IDs and saves tasks.md once. Returns
    // how many were unticked; IDs that are unknown or already open are ignored.
    public static int MarkOpen(string tasksPath, IReadOnlyList<string> taskIds)
    {
        if (taskIds.Count == 0 || !File.Exists(tasksPath))
        {
            return 0;
        }

        var document = SpecParser.Parse(File.ReadAllText(tasksPath));
        var assigner = TaskIdAssigner.Assign(document);
        var editor = new SpecEditor(document);
        var unticked = taskIds
            .Select(assigner.Find)
            .OfType<SpecItem>()
            .Distinct()
            .Count(item => editor.SetChecked(item, false));
        if (unticked > 0)
        {
            File.WriteAllText(tasksPath, SpecSerializer.Serialize(document));
        }

        return unticked;
    }
}
