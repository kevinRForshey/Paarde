using System.Text;

using Paarde.Presentation.Models;

namespace Paarde.Presentation.ViewModels.Prompt;

// specs/code-mode T12 (R5.1, R5.2), design §4. Pure: turns the focused editor's file and selection
// into context chips, and puts the chips that weren't removed in front of the user's prompt. It adds
// no spec, phase or task text; the only task context is T21's chip while a task is edited by hand.
public static class CodePromptBuilder
{
    // A selection longer than this is cut, so a select-all doesn't send a whole large file twice.
    public const int MaxSelectionLength = 8000;

    public static IReadOnlyList<PromptContextChip> ChipsFor(string? filePath, EditorSelection? selection, string? projectRoot)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return [];
        }

        var relative = RelativePath(filePath, projectRoot);
        var chips = new List<PromptContextChip>
        {
            new(PromptContextKind.File, relative, $"The file open in the editor is {relative}."),
        };

        if (selection is { Text.Length: > 0 })
        {
            var lines = selection.StartLine == selection.EndLine
                ? $"line {selection.StartLine}"
                : $"lines {selection.StartLine}-{selection.EndLine}";
            var text = selection.Text.Length > MaxSelectionLength
                ? selection.Text[..MaxSelectionLength] + "\n…(selection cut short)"
                : selection.Text;
            chips.Add(new(
                PromptContextKind.Selection,
                $"{Path.GetFileName(filePath)}:{(selection.StartLine == selection.EndLine ? $"{selection.StartLine}" : $"{selection.StartLine}-{selection.EndLine}")}",
                $"The user selected {lines} of {relative}:\n```\n{text}\n```"));
        }

        return chips;
    }

    // T21 (R9.5): the task being edited by hand, with the requirement IDs it covers.
    public static PromptContextChip TaskChip(ManualTask task)
    {
        var covers = task.RequirementIds.Count > 0 ? $" (covers {string.Join(", ", task.RequirementIds)})" : string.Empty;
        return new(PromptContextKind.Task, task.TaskId, $"The user is working on task {task.TaskId}: {task.TaskText}{covers}.");
    }

    public static string Compose(string prompt, IEnumerable<PromptContextChip> chips)
    {
        var context = chips.Select(c => c.Context).ToList();
        if (context.Count == 0)
        {
            return prompt;
        }

        var builder = new StringBuilder("Context:\n");
        foreach (var line in context)
        {
            builder.Append("- ").Append(line).Append('\n');
        }

        return builder.Append('\n').Append(prompt).ToString();
    }

    private static string RelativePath(string filePath, string? projectRoot)
    {
        if (string.IsNullOrEmpty(projectRoot))
        {
            return filePath;
        }

        var relative = Path.GetRelativePath(projectRoot, filePath);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? filePath : relative;
    }
}
