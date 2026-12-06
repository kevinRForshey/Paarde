namespace Paarde.Presentation.Services;

// The Spec ToDo page's per-working-directory state (specs/spec-todo design "Settings"). One key
// holding a dictionary rather than one key per directory, so the settings file doesn't grow a new
// top-level entry for every directory ever opened.
public static class SpecTodoSettingsKeys
{
    public const string Workspaces = "SpecTodoWorkspaces";
}

public enum SpecTodoFilter
{
    All,
    Open,
    Done,
}

public enum SpecTodoViewMode
{
    Hierarchy,
    ByKind,
}

public sealed class SpecTodoWorkspaceState
{
    public string? SpecPath { get; set; }

    // Files opened with Browse… that discovery doesn't find (R2.2).
    public List<string> ExtraSpecPaths { get; set; } = new();

    public bool AutoSave { get; set; }

    public SpecTodoFilter Filter { get; set; }

    public SpecTodoViewMode ViewMode { get; set; }

    // Item keys of collapsed rows, each prefixed "<specPath>|" so one directory can remember the
    // expansion of several specs (R3.8).
    public List<string> CollapsedKeys { get; set; } = new();

    // A folder picked with "Choose Folder…" whose Markdown files (in all subfolders) the spec-file
    // tree lists; null lists the working directory's.
    public string? SpecFolder { get; set; }

    public bool ShowSpecFiles { get; set; } = true;

    public bool ShowDocument { get; set; } = true;

    // The document pane shows the raw Markdown instead of the rendered preview.
    public bool DocumentAsSource { get; set; }
}

// One entry in the spec picker; DisplayPath is relative to the working directory when the file is
// inside it.
public sealed record SpecFileOption(string FullPath, string DisplayPath)
{
    public override string ToString() => DisplayPath;
}
