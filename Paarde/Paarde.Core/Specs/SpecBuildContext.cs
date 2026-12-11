using System.Text.RegularExpressions;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Specs;

// One open task as the Build step shows it and the Build prompt lists it: its ID (T3, #4), its
// title without the leading ID or the trailing requirement group, and the requirements it covers.
public sealed record BuildTask(string Id, string Title, IReadOnlyList<string> Covers)
{
    public string CoversText => string.Join(", ", Covers);

    public bool HasCovers => Covers.Count > 0;

    // The task in the document it came from, when there is one (to tick it).
    public SpecItem? Item { get; init; }
}

// specs/sdd-workflow R6.1, T20: what the Build step needs from the open spec: the gate (may it be
// built yet?), the open tasks with their IDs and covered requirements, and the requirements and
// design documents the prompt includes for context.
public sealed partial class SpecBuildContext
{
    public SpecBuildContext(SpecFolder spec, GateResult gate, IReadOnlyList<BuildTask> openTasks, string? requirementsText, string? designText)
    {
        Spec = spec;
        Gate = gate;
        OpenTasks = openTasks;
        RequirementsText = requirementsText;
        DesignText = designText;
    }

    public SpecFolder Spec { get; }

    public GateResult Gate { get; }

    public IReadOnlyList<BuildTask> OpenTasks { get; }

    public string? RequirementsText { get; }

    public string? DesignText { get; }

    public bool CanBuild => Gate.CanBuild;

    // specs/<name>/tasks.md is a folder spec; any other file is a single document.
    public static SpecFolder SpecFor(string tasksPath) =>
        string.Equals(Path.GetFileName(tasksPath), SpecFolder.TasksFileName, StringComparison.OrdinalIgnoreCase)
            ? SpecFolder.ForFolder(Path.GetDirectoryName(tasksPath)!, tasksPath: tasksPath)
            : SpecFolder.ForDocument(Path.GetFileNameWithoutExtension(tasksPath), tasksPath);

    // tasksDocument is the task list as the app has it (it may hold edits not yet on disk); without
    // one, tasks.md is read from disk. readFile defaults to the file system.
    public static SpecBuildContext Load(string tasksPath, SpecDocument? tasksDocument = null, Func<string, string?>? readFile = null)
    {
        readFile ??= SpecGate.ReadFileOrNull;
        var spec = SpecFor(tasksPath);
        var status = spec.FolderPath is { } folder ? SpecStatusFile.Read(folder) : new SpecStatus();
        var gate = SpecGate.Evaluate(spec, status, readFile);
        var document = tasksDocument ?? (readFile(tasksPath) is { } text ? SpecParser.Parse(text) : null);
        var tasks = document is null ? [] : TasksOf(document);
        var requirements = spec.IsSingleDocument ? null : readFile(spec.RequirementsPath);
        var design = spec.IsSingleDocument ? null : readFile(spec.DesignPath);
        return new SpecBuildContext(spec, gate, tasks, requirements, design);
    }

    public static IReadOnlyList<BuildTask> TasksOf(SpecDocument document) =>
        TaskIdAssigner.Assign(document).Open
            .Select(t => BuildTaskOf(t.Id, t.Item))
            .ToList();

    public static BuildTask BuildTaskOf(string id, SpecItem item)
    {
        var covers = TraceabilityReport.ExtractReferences(item);
        return new BuildTask(id, DisplayTitle(item.Title, covers.Count > 0), covers) { Item = item };
    }

    // "**T3** Parse the CSV _(R1.1)_" → "Parse the CSV". Falls back to the raw title if stripping
    // would leave nothing.
    public static string DisplayTitle(string title, bool stripReferences = true)
    {
        var text = title;
        if (TaskIdAssigner.LeadingId(text) is not null)
        {
            text = LeadingIdPattern().Replace(text, string.Empty, 1);
        }

        if (stripReferences)
        {
            text = TrailingGroupPattern().Replace(text, string.Empty, 1);
        }

        text = text.Trim();
        return text.Length == 0 ? title.Trim() : text;
    }

    // specs/ease-of-use R9.2: "T1 Add item _(R1.1)_" → "T1 Add item", for rows that show the
    // references as chips. Keeps the task ID; falls back to the raw title if nothing would be left.
    public static string WithoutReferences(string title)
    {
        var text = TrailingGroupPattern().Replace(title, string.Empty, 1).Trim();
        return text.Length == 0 ? title.Trim() : text;
    }

    [GeneratedRegex(@"^\s*(?:\*\*)?[A-Z]?\d+[a-z]?(?:\.\d+)*(?:\*\*)?\s*[:.)\-–—]?\s*")]
    private static partial Regex LeadingIdPattern();

    [GeneratedRegex(@"\s*[_*]?[(\[][^()\[\]]*[)\]][_*]?\s*\.?\s*$")]
    private static partial Regex TrailingGroupPattern();
}
