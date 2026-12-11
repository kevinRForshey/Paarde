using System.Text;
using Paarde.Core.Specs;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

// Epic 35: the prompts the flow prefills on Compose. Prefilled only, never auto-run: the user
// always presses Run themselves.
public static class FlowPrompts
{
    private const int MaxListedItems = 25;

    // specs/sdd-workflow R6.1, T20: one task per run. The agent builds the first open task only;
    // the rest are listed so it knows what not to start. Includes the requirements and design
    // (each cut at SpecPrompts.MaxUpstreamChars) and asks for the finished ID in completedTasks.
    public static string Implement(
        string? specPath,
        string workingDirectoryPath,
        IReadOnlyList<BuildTask> openTasks,
        string? requirementsText = null,
        string? designText = null)
    {
        var builder = new StringBuilder();
        if (openTasks.Count == 0)
        {
            return string.Empty;
        }

        var task = openTasks[0];
        builder.Append("Implement one task from the spec ").Append(Relative(specPath, workingDirectoryPath)).AppendLine(":");
        builder.Append("- ").AppendLine(Line(task));
        builder.AppendLine();
        builder.AppendLine("Build only this task. Don't start any other task, even a small one: the user reviews and tests each task before the next.");
        var later = openTasks.Skip(1).Select(Line).ToList();
        if (later.Count > 0)
        {
            AppendItems(builder, "Later tasks (for context only, don't build these now):", later);
        }

        builder.AppendLine();
        var context = new[] { ("requirements.md", requirementsText), ("design.md", designText) }
            .Where(d => !string.IsNullOrWhiteSpace(d.Item2))
            .ToList();
        if (context.Count == 0)
        {
            builder.AppendLine("Read the spec's requirements and design documents in the same folder, if there are any, for context.");
        }
        else
        {
            builder.Append("The spec's ").Append(string.Join(" and ", context.Select(d => d.Item1)))
                .AppendLine(context.Count == 1 ? " is below for context." : " are below for context.");
        }

        if (task.Id.Length > 0)
        {
            builder.Append("When you finish the task completely, include its ID (").Append(task.Id).AppendLine(") in `completedTasks`.");
        }

        foreach (var (fileName, text) in context)
        {
            builder.AppendLine();
            builder.Append("The spec's ").Append(fileName).AppendLine(":");
            builder.AppendLine();
            builder.AppendLine("````markdown");
            builder.AppendLine(SpecPrompts.Truncate(text!.TrimEnd(), fileName));
            builder.AppendLine("````");
        }

        return builder.ToString().TrimEnd();
    }

    // An empty request: the Build step then loads the next open task when it opens (one task per
    // run). Test and Save use it to start the next round.
    public static PromptLaunchRequest NextTaskRequest(string workingDirectoryPath) =>
        new(string.Empty, workingDirectoryPath, AutoRun: false);

    // The Build step's title for a one-task run: "Build T3: Parse the CSV".
    public static string TaskTitle(BuildTask task) =>
        task.Id.Length > 0 ? $"Build {task.Id}: {task.Title}" : $"Build: {task.Title}";

    // "[T3] Parse the CSV (covers R1.1, R1.2)"; a task without an ID is just its title.
    public static string Line(BuildTask task)
    {
        var line = task.Id.Length > 0 ? $"[{task.Id}] {task.Title}" : task.Title;
        return task.HasCovers ? $"{line} (covers {task.CoversText})" : line;
    }

    // The Build step's plain summary line: "T3 Parse the CSV · R1.1, R1.2".
    public static string SummaryLine(BuildTask task)
    {
        var line = task.Id.Length > 0 ? $"{task.Id} {task.Title}" : task.Title;
        return task.HasCovers ? $"{line} · {task.CoversText}" : line;
    }

    public static string Fix(string? specPath, string workingDirectoryPath, IReadOnlyList<(string Name, string Excerpt)> failures, IReadOnlyList<BuildTask> openTasks)
    {
        var builder = new StringBuilder();
        builder.AppendLine("The last change didn't pass its checks. Fix the failures below.");
        if (!string.IsNullOrEmpty(specPath))
        {
            builder.Append("The work follows the spec ").Append(Relative(specPath, workingDirectoryPath)).AppendLine(".");
        }

        foreach (var (name, excerpt) in failures)
        {
            builder.AppendLine();
            builder.Append("Check failed: ").AppendLine(name);
            builder.AppendLine("```");
            builder.AppendLine(excerpt.Length == 0 ? "(no output)" : excerpt);
            builder.AppendLine("```");
        }

        builder.AppendLine();
        builder.AppendLine("Only fix these failures. Don't start any open spec task: the user builds those one at a time.");
        if (openTasks.Count > 0)
        {
            AppendItems(builder, "Spec tasks that are still open (for context only):", openTasks.Select(Line).ToList());
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendItems(StringBuilder builder, string heading, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        builder.AppendLine(heading);
        foreach (var item in items.Take(MaxListedItems))
        {
            builder.Append("- ").AppendLine(item);
        }

        if (items.Count > MaxListedItems)
        {
            builder.Append("- …and ").Append(items.Count - MaxListedItems).AppendLine(" more");
        }
    }

    private static string Relative(string? path, string workingDirectoryPath)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "(none open)";
        }

        try
        {
            return string.IsNullOrEmpty(workingDirectoryPath) ? path : Path.GetRelativePath(workingDirectoryPath, path).Replace('\\', '/');
        }
        catch (ArgumentException)
        {
            return path;
        }
    }
}
