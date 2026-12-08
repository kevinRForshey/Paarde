namespace Paarde.Core.Specs;

// specs/sdd-workflow R1.1: the three phases of a spec, in the order they unlock.
public enum SpecPhase
{
    Requirements,
    Design,
    Tasks,
}

// specs/sdd-workflow R2.1, R2.9.
public enum PhaseStatus
{
    Missing,
    Draft,
    Approved,
    Changed,
    Skipped,
}

// Full: all three phases. Quick: Tasks only (R2.9). SingleDocument: a loose Markdown file such as
// ROADMAP.md that behaves as a plain task list, as before Epic 36 (R1.2).
public enum SpecKind
{
    Full,
    Quick,
    SingleDocument,
}

// specs/sdd-workflow R1.1: one spec the user can pick. For a folder spec every phase path is where
// that phase's document lives or will live (it may not exist yet); for a single document only
// TasksPath is meaningful and it is the document itself.
public sealed record SpecFolder(
    string Name,
    string? FolderPath,
    string RequirementsPath,
    string DesignPath,
    string TasksPath)
{
    public const string RequirementsFileName = "requirements.md";

    public const string DesignFileName = "design.md";

    public const string TasksFileName = "tasks.md";

    public bool IsSingleDocument => FolderPath is null;

    public static SpecFolder ForFolder(string folderPath, string? requirementsPath = null, string? designPath = null, string? tasksPath = null) =>
        new(
            Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath)),
            folderPath,
            requirementsPath ?? Path.Combine(folderPath, RequirementsFileName),
            designPath ?? Path.Combine(folderPath, DesignFileName),
            tasksPath ?? Path.Combine(folderPath, TasksFileName));

    public static SpecFolder ForDocument(string name, string documentPath) =>
        new(name, null, string.Empty, string.Empty, documentPath);

    // The document a phase lives in; null for the phases a single document doesn't have.
    public string? PathFor(SpecPhase phase) => phase switch
    {
        SpecPhase.Tasks => TasksPath,
        _ when IsSingleDocument => null,
        SpecPhase.Requirements => RequirementsPath,
        SpecPhase.Design => DesignPath,
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    public static string FileNameFor(SpecPhase phase) => phase switch
    {
        SpecPhase.Requirements => RequirementsFileName,
        SpecPhase.Design => DesignFileName,
        SpecPhase.Tasks => TasksFileName,
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };
}
