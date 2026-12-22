using System.Collections.Specialized;
using System.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/tool-window-shell R5.2.2/R5.2.3: the active spec's name, its phases under it, and the
// task list under Tasks. Clicking a phase opens the Spec step on it.
public sealed class SpecTreeSource : IFlowTreeSource
{
    private readonly SpecStepViewModel _spec;
    private readonly ISpecStepNavigator _navigator;
    private SpecWorkspaceViewModel? _workspace;

    public SpecTreeSource(SpecStepViewModel spec, ISpecStepNavigator navigator)
    {
        _spec = spec;
        _navigator = navigator;
        spec.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SpecStepViewModel.Workspace))
            {
                Attach(spec.Workspace);
            }
        };
        Attach(spec.Workspace);
    }

    public FlowStep Step => FlowStep.Spec;

    public event EventHandler? Changed;

    private void Attach(SpecWorkspaceViewModel? workspace)
    {
        if (ReferenceEquals(workspace, _workspace))
        {
            return;
        }

        if (_workspace is not null)
        {
            _workspace.Changed -= OnChanged;
            foreach (var phase in _workspace.Phases)
            {
                phase.PropertyChanged -= OnPhaseChanged;
                phase.Checklist.CollectionChanged -= OnChecklistChanged;
            }
        }

        _workspace = workspace;
        if (workspace is not null)
        {
            workspace.Changed += OnChanged;
            foreach (var phase in workspace.Phases)
            {
                phase.PropertyChanged += OnPhaseChanged;
                phase.Checklist.CollectionChanged += OnChecklistChanged;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    private void OnPhaseChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecPhaseViewModel.Status) or nameof(SpecPhaseViewModel.IsSelected) or nameof(SpecPhaseViewModel.ProgressText))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnChecklistChanged(object? sender, NotifyCollectionChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    public IReadOnlyList<FlowTreeItem> GetChildren()
    {
        if (_workspace is null)
        {
            return [];
        }

        var phases = _workspace.VisiblePhases.Select(PhaseItem).ToList();
        var approved = phases.Count > 0 && phases.All(p => p.Shape == FlowShape.Approved);
        var name = _workspace.Spec.Name;
        return
        [
            new FlowTreeItem(
                Key: $"spec:{name}",
                Kind: FlowTreeNodeKind.Spec,
                Title: name,
                Shape: approved ? FlowShape.Approved : FlowShape.Draft,
                ToolTip: approved ? $"{name}: every phase approved" : $"{name}: the spec you're working on",
                Activate: new CommunityToolkit.Mvvm.Input.RelayCommand(() => _navigator.ShowPhase(null)),
                Children: phases),
        ];
    }

    private FlowTreeItem PhaseItem(SpecPhaseViewModel phase)
    {
        var tasks = phase.IsTasks
            ? phase.Checklist.Where(r => r.IsTask).Select((r, i) => new FlowTreeItem(
                Key: $"spec:task:{i}:{r.Title}",
                Kind: FlowTreeNodeKind.Task,
                Title: r.Title,
                Shape: r.IsDone ? FlowShape.Checked : FlowShape.Unchecked,
                Detail: r.HasReferences ? r.ReferencesText : null,
                ToolTip: $"{r.Title}: {(r.IsDone ? "done" : "to do")}",
                TaskId: r.CanEditByHand ? r.TaskId : null)).ToList()
            : [];

        return new FlowTreeItem(
            Key: $"spec:phase:{phase.Phase}",
            Kind: FlowTreeNodeKind.Phase,
            Title: phase.Title,
            Shape: ShapeFor(phase.Status),
            Detail: phase.IsTasks && !string.IsNullOrEmpty(phase.ProgressText) ? phase.ProgressText : phase.StatusChipText,
            ToolTip: $"{phase.Title}: {phase.StatusText}",
            Activate: new CommunityToolkit.Mvvm.Input.RelayCommand(() => _navigator.ShowPhase(phase.Phase)),
            Children: tasks);
    }

    public static FlowShape ShapeFor(PhaseStatus status) => status switch
    {
        PhaseStatus.Approved => FlowShape.Approved,
        PhaseStatus.Draft => FlowShape.Draft,
        PhaseStatus.Changed => FlowShape.Changed,
        _ => FlowShape.NotStarted,
    };
}

// R5.2.4: the task Build is working on, and the one after it.
public sealed class BuildTreeSource : IFlowTreeSource
{
    private readonly BuildStepViewModel _build;

    public BuildTreeSource(BuildStepViewModel build)
    {
        _build = build;
        build.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(BuildStepViewModel.Tasks) or nameof(BuildStepViewModel.NextTask) or nameof(BuildStepViewModel.Phase))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public FlowStep Step => FlowStep.Implement;

    public event EventHandler? Changed;

    public IReadOnlyList<FlowTreeItem> GetChildren()
    {
        var running = _build.Phase == BuildPhase.Running;
        var items = _build.Tasks.Select(t => new FlowTreeItem(
            Key: $"build:{t.Id}",
            Kind: FlowTreeNodeKind.Task,
            Title: t.Title,
            Shape: running ? FlowShape.Running : FlowShape.Current,
            Detail: t.Id,
            ToolTip: $"{t.Id} {t.Title}: {(running ? "the agent is working on it" : "this round's task")}",
            TaskId: running || string.IsNullOrEmpty(t.Id) ? null : t.Id)).ToList();

        if (_build.NextTask is { } next && items.All(i => i.Key != $"build:{next.Id}"))
        {
            items.Add(new FlowTreeItem($"build:{next.Id}", FlowTreeNodeKind.Task, next.Title, FlowShape.NotStarted, next.Id,
                $"{next.Id} {next.Title}: next", TaskId: string.IsNullOrEmpty(next.Id) ? null : next.Id));
        }

        return items;
    }
}

// R5.2.4: the Test step's checks and how they did.
public sealed class TestTreeSource : IFlowTreeSource
{
    private readonly TestViewModel _test;

    public TestTreeSource(TestViewModel test)
    {
        _test = test;
        test.Checks.CollectionChanged += (_, e) =>
        {
            foreach (var row in e.NewItems?.OfType<CheckRowViewModel>() ?? [])
            {
                row.PropertyChanged += OnRowChanged;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        };
        foreach (var row in test.Checks)
        {
            row.PropertyChanged += OnRowChanged;
        }
    }

    public FlowStep Step => FlowStep.Test;

    public event EventHandler? Changed;

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CheckRowViewModel.State))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public IReadOnlyList<FlowTreeItem> GetChildren() =>
        _test.Checks.Select(c => new FlowTreeItem(
            Key: $"check:{c.Name}",
            Kind: FlowTreeNodeKind.Check,
            Title: c.Name,
            Shape: ShapeFor(c.State),
            Detail: string.IsNullOrEmpty(c.DurationText) ? null : c.DurationText,
            ToolTip: $"{c.Name}: {c.StateText}")).ToList();

    public static FlowShape ShapeFor(CheckState state) => state switch
    {
        CheckState.Running => FlowShape.Running,
        CheckState.Passed => FlowShape.Passed,
        CheckState.Failed or CheckState.TimedOut or CheckState.Cancelled => FlowShape.Failed,
        _ => FlowShape.NotStarted,
    };
}

// R5.2.4: the files Save will commit.
public sealed class SaveTreeSource : IFlowTreeSource
{
    private readonly GitViewModel _git;

    public SaveTreeSource(GitViewModel git)
    {
        _git = git;
        git.Changes.CollectionChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public FlowStep Step => FlowStep.Git;

    public event EventHandler? Changed;

    public IReadOnlyList<FlowTreeItem> GetChildren() =>
        _git.Changes.Select(c => new FlowTreeItem(
            Key: $"file:{c.Path}",
            Kind: FlowTreeNodeKind.File,
            Title: c.FileName,
            Shape: FlowShape.Changed,
            Detail: c.StatusLetter,
            ToolTip: $"{c.Path} ({c.StatusLetter})")).ToList();
}
