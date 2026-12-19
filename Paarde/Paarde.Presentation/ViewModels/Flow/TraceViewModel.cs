using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/spec-closed-loop R2.7–R2.9: the Spec step's Trace tab. The Spec step attaches it to each spec
// it opens. It rebuilds when the spec reloads (a save or a change on disk), when trace.json changes
// (an apply, undo or revert) and when a project scan finishes. It scans when attached, when the Test
// step opens (R2.6) and on Rescan.
public sealed partial class TraceViewModel : ObservableObject
{
    public const string NoIdsText = "Give requirements IDs (R1, R1.1 …) to trace them";
    public const string SingleDocumentText = "This spec is a single document. Split it into requirements and tasks to trace requirements to code.";

    private readonly IIdMentionIndex _index;
    private readonly IUiDispatcher _dispatcher;
    private readonly IWorkbenchDocuments? _documents;
    private SpecWorkspaceViewModel? _workspace;
    private string? _projectRoot;
    private SpecTrace _trace = SpecTrace.Empty;
    private FlowStep? _lastStep;

    public TraceViewModel(IIdMentionIndex index, ITraceStore traceStore, IUiDispatcher dispatcher,
        IWorkbenchDocuments? documents = null, IFlowCoordinator? coordinator = null)
    {
        _index = index;
        _dispatcher = dispatcher;
        _documents = documents;
        _index.ScanCompleted += (_, _) => _dispatcher.Post(() =>
        {
            IsScanning = _index.IsScanning;
            Rebuild();
        });
        traceStore.Changed += (_, folder) => _dispatcher.Post(() =>
        {
            if (IsOpenSpec(folder))
            {
                Rebuild();
            }
        });
        if (coordinator is not null)
        {
            coordinator.StateChanged += (_, _) => OnStepShown(coordinator.CurrentStep);
        }

        Filters = [.. Enum.GetValues<TraceFilter>().Select(f => new TraceFilterOption(this, f))];
    }

    public ObservableCollection<TraceRowViewModel> Rows { get; } = [];

    // specs/spec-closed-loop T25: what the Verify card builds its items from. Rebuilt fires after each
    // rebuild (attach, spec change, scan, trace write).
    public event EventHandler? Rebuilt;

    public SpecWorkspaceViewModel? Workspace => _workspace;

    public string? ProjectRoot => _projectRoot;

    public SpecTrace Trace => _trace;

    public IReadOnlyList<IdMention> Mentions => _index.Mentions;

    public IReadOnlyList<TraceFilterOption> Filters { get; }

    [ObservableProperty]
    private TraceFilter filter;

    // R2.9 / NFR-5: shown in place of the table; null when there's something to trace.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTable))]
    private string? emptyText = NoIdsText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RescanCommand))]
    private bool isScanning;

    [ObservableProperty]
    private string summary = string.Empty;

    public bool HasTable => EmptyText is null;

    // "No rows match this filter" when the filter hides every row.
    public bool HasNoFilteredRows => HasTable && Rows.Count == 0;

    public void Attach(SpecWorkspaceViewModel? workspace, string? projectRoot)
    {
        if (_workspace is not null)
        {
            _workspace.Changed -= OnWorkspaceChanged;
        }

        _index.Cancel();
        _workspace = workspace;
        _projectRoot = projectRoot;
        Filter = TraceFilter.All;
        if (workspace is not null)
        {
            workspace.Changed += OnWorkspaceChanged;
        }

        Rebuild();
        StartScan();
    }

    // R2.6: a scan each time the Test step is opened.
    internal void OnStepShown(FlowStep step)
    {
        if (step == _lastStep)
        {
            return;
        }

        _lastStep = step;
        if (step == FlowStep.Test)
        {
            StartScan();
        }
    }

    // The button waits for the running scan; the automatic scans replace it (the index cancels it).
    [RelayCommand(CanExecute = nameof(CanRescan))]
    private void Rescan() => StartScan();

    private bool CanRescan() => !IsScanning && CanScan();

    private bool CanScan() => _projectRoot is not null && _workspace?.Spec.FolderPath is not null && HasTable;

    private void StartScan()
    {
        if (!CanScan() || IdsToFind() is not { Count: > 0 } ids)
        {
            return;
        }

        IsScanning = true;
        _ = ScanAsync(_projectRoot!, _workspace!.Spec.FolderPath!, ids);
    }

    private async Task ScanAsync(string root, string specFolder, IReadOnlySet<string> ids)
    {
        try
        {
            await _index.ScanAsync(root, specFolder, ids).ConfigureAwait(false);
        }
        finally
        {
            _dispatcher.Post(() => IsScanning = _index.IsScanning);
        }
    }

    // R2.7: a file or mention opens in the editor at its line.
    [RelayCommand]
    private void OpenLocation(TraceLocation? location)
    {
        if (location is not null && _projectRoot is not null)
        {
            _documents?.OpenFile(Path.Combine(_projectRoot, location.Path), location.Line > 0 ? new LspPosition(location.Line - 1, 0) : null);
        }
    }

    partial void OnFilterChanged(TraceFilter value)
    {
        ShowRows();
        foreach (var option in Filters)
        {
            option.Refresh();
        }
    }

    internal int CountOf(TraceFilter filter) => _trace.CountOf(filter);

    private void OnWorkspaceChanged(object? sender, EventArgs e) => Rebuild();

    private bool IsOpenSpec(string folder) =>
        _workspace?.Spec.FolderPath is { } open &&
        string.Equals(Path.GetFullPath(open).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // The spec's requirement IDs and its tasks' own IDs (not the "#3" stand-ins for unnamed tasks).
    private HashSet<string>? IdsToFind()
    {
        if (_workspace?.RequirementsIndex is not { } index)
        {
            return null;
        }

        var ids = new HashSet<string>(index.Ids, StringComparer.Ordinal);
        if (_workspace.TasksDocument is { } tasks)
        {
            ids.UnionWith(TaskIdAssigner.Assign(tasks).All.Select(t => t.Id).Where(id => !id.StartsWith('#')));
        }

        return ids;
    }

    private void Rebuild()
    {
        var ws = _workspace;
        EmptyText = ws is null || ws.RequirementsIndex is not { Leaves.Count: > 0 }
            ? ws?.Kind == SpecKind.SingleDocument ? SingleDocumentText : NoIdsText
            : null;
        if (EmptyText is not null || ws?.RequirementsIndex is not { } index)
        {
            _trace = SpecTrace.Empty;
        }
        else
        {
            var tasks = ws.TasksDocument ?? Core.SpecTodo.SpecParser.Parse(string.Empty);
            var changed = ws.PendingRequirementChanges?.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries = ws.Spec.FolderPath is { } folder ? TraceFile.Read(folder) : [];
            _trace = SpecTrace.Build(index, ws.Coverage ?? TraceabilityReport.Build(index, tasks), TaskIdAssigner.Assign(tasks), entries,
                _index.Mentions, changed);
        }

        ShowRows();
        foreach (var option in Filters)
        {
            option.Refresh();
        }

        OnPropertyChanged(nameof(HasTable));
        RescanCommand.NotifyCanExecuteChanged();
        Rebuilt?.Invoke(this, EventArgs.Empty);
    }

    private void ShowRows()
    {
        var expanded = Rows.Where(r => r.IsExpanded).Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Rows.Clear();
        foreach (var row in _trace.Filter(Filter))
        {
            Rows.Add(new TraceRowViewModel(row, OpenLocationCommand) { IsExpanded = expanded.Contains(row.Id) });
        }

        var rows = _trace.Rows;
        Summary = rows.Count == 0
            ? string.Empty
            : $"{rows.Count(r => r.Tasks.Count > 0)} of {rows.Count} requirements have tasks · {rows.Count(r => r.HasTests)} of {rows.Count} have tests";
        OnPropertyChanged(nameof(HasNoFilteredRows));
    }
}

// R2.8: a filter chip with its count, "No tests (3)".
public sealed partial class TraceFilterOption(TraceViewModel owner, TraceFilter filter) : ObservableObject
{
    public TraceFilter Filter { get; } = filter;

    public string Label => $"{Name} ({owner.CountOf(Filter)})";

    public bool IsSelected
    {
        get => owner.Filter == Filter;
        set
        {
            if (value)
            {
                owner.Filter = Filter;
            }
        }
    }

    private string Name => Filter switch
    {
        TraceFilter.NoTasks => "No tasks",
        TraceFilter.NoTests => "No tests",
        TraceFilter.Changed => "Changed",
        _ => "All",
    };

    internal void Refresh()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(IsSelected));
    }
}

// A file or line the Trace view can open (R2.7). Line 0 opens the file at its top.
public sealed record TraceLocation(string Path, int Line, string Text, string Detail, bool IsTest)
{
    public string AccessibleName => $"Open {Text}{(Detail.Length > 0 ? ", " + Detail : "")}";
}

// R2.7: one leaf requirement's row: ID, one-line text, tasks done / total, files and tests, and the
// expanded lists.
public sealed partial class TraceRowViewModel : ObservableObject
{
    public TraceRowViewModel(RequirementTraceRow row, System.Windows.Input.ICommand openLocation)
    {
        Row = row;
        OpenLocationCommand = openLocation;
        Files = [.. row.Files.Select(f => new TraceLocation(f.Path, 0, f.Path, $"+{f.Added} −{f.Removed} · {string.Join(", ", f.TaskIds)}", false))];
        Code = [.. row.CodeMentions.Select(Location)];
        Tests = [.. row.TestMentions.Select(Location)];
    }

    public RequirementTraceRow Row { get; }

    public System.Windows.Input.ICommand OpenLocationCommand { get; }

    [ObservableProperty]
    private bool isExpanded;

    public string Id => Row.Id;

    public string Text => Row.Text;

    public IReadOnlyList<TracedTask> Tasks => Row.Tasks;

    public IReadOnlyList<TraceLocation> Files { get; }

    public IReadOnlyList<TraceLocation> Code { get; }

    public IReadOnlyList<TraceLocation> Tests { get; }

    public bool HasTasks => Row.Tasks.Count > 0;

    public bool HasFiles => Files.Count > 0;

    public bool HasCode => Code.Count > 0;

    public bool HasTests => Tests.Count > 0;

    public string TasksText => Row.Tasks.Count == 0 ? "No tasks" : $"{Row.DoneCount} / {Row.Tasks.Count}";

    public string FilesText => Count(Row.Files.Count, "file");

    public string TestsText => Tests.Count == 0 ? "No tests" : Count(Tests.Count, "test");

    public bool IsChanged => Row.IsChanged;

    // NFR-6: the row's state in words for screen readers.
    public string AccessibleName =>
        $"{Id}: {Text}. Tasks {TasksText}. {FilesText}. {TestsText}.{(IsChanged ? " Requirement changed." : "")}";

    private static TraceLocation Location(IdMention m) => new(m.Path, m.Line, $"{m.Path}:{m.Line}", m.Id, m.IsTest);

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}
