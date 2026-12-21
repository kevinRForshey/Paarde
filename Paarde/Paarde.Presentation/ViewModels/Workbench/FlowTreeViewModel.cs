using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels.Workbench;

// Children of one step in the Flow tree (Spec phases and tasks, Build tasks, Test checks, Save
// files). Changed tells the tree to rebuild; the tree coalesces bursts into one rebuild.
public interface IFlowTreeSource
{
    FlowStep Step { get; }

    event EventHandler? Changed;

    IReadOnlyList<FlowTreeItem> GetChildren();
}

// specs/tool-window-shell R5.2: the Flow tool window. One node per step, built from the same
// FlowRailStepViewModel the toolbar stepper shows (so they can't disagree), with each step's
// children under it. Rebuilds are coalesced onto one UI tick and update nodes in place by key.
public sealed partial class FlowTreeViewModel : ObservableObject
{
    private readonly FlowRailViewModel _rail;
    private readonly IUiDispatcher _dispatcher;
    private readonly IReadOnlyList<IFlowTreeSource> _sources;
    private readonly HashSet<string> _userCollapsed = [];
    private readonly HashSet<string> _userExpanded = [];
    private bool _rebuildPending;
    private bool _applying;

    public FlowTreeViewModel(FlowRailViewModel rail, IUiDispatcher dispatcher, IEnumerable<IFlowTreeSource> sources, ManualTaskBarViewModel? manualTask = null)
    {
        ManualTask = manualTask;
        _rail = rail;
        _dispatcher = dispatcher;
        _sources = sources.ToList();

        foreach (var step in rail.Steps)
        {
            step.PropertyChanged += (_, _) => Invalidate();
        }

        foreach (var source in _sources)
        {
            source.Changed += (_, _) => Invalidate();
        }

        Rebuild();
    }

    public ObservableCollection<FlowTreeNode> Nodes { get; } = [];

    // specs/code-mode T21 (R9.1): task rows' Edit code by hand button binds here with the row's TaskId.
    public ManualTaskBarViewModel? ManualTask { get; }

    public int RebuildCount { get; private set; }

    // Marks the tree dirty; one rebuild runs on the next dispatcher tick however many changes came.
    public void Invalidate()
    {
        if (_rebuildPending)
        {
            return;
        }

        _rebuildPending = true;
        _dispatcher.Post(() =>
        {
            _rebuildPending = false;
            Rebuild();
        });
    }

    public void Rebuild()
    {
        RebuildCount++;
        var items = _rail.Steps.Select(StepItem).ToList();
        _applying = true;
        try
        {
            Sync(Nodes, items, depth: 0);
        }
        finally
        {
            _applying = false;
        }
    }

    private FlowTreeItem StepItem(FlowRailStepViewModel step)
    {
        var children = _sources.Where(s => s.Step == step.Step).SelectMany(s => s.GetChildren()).ToList();
        return new FlowTreeItem(
            Key: $"step:{step.Step}",
            Kind: FlowTreeNodeKind.Step,
            Title: step.Title,
            Shape: ShapeFor(step),
            Detail: step.HasSubText ? step.SubText : null,
            ToolTip: step.ToolTip,
            Activate: step.GoCommand,
            IsEnabled: !step.IsBlocked,
            Children: step.IsBlocked ? [] : children);
    }

    public static FlowShape ShapeFor(FlowRailStepViewModel step) =>
        step.IsCurrent ? FlowShape.Current
        : step.IsDone ? FlowShape.Done
        : step.IsBlocked ? FlowShape.Blocked
        : step.IsWaiting ? FlowShape.Waiting
        : FlowShape.NotStarted;

    // Updates target to match items, reusing nodes with the same key in place.
    private void Sync(ObservableCollection<FlowTreeNode> target, IReadOnlyList<FlowTreeItem> items, int depth)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var existing = target.Skip(i).FirstOrDefault(n => n.Key == item.Key);
            FlowTreeNode node;
            if (existing is null)
            {
                node = new FlowTreeNode(item.Key, item.Kind);
                node.PropertyChanged += OnNodePropertyChanged;
                target.Insert(i, node);
            }
            else
            {
                node = existing;
                var at = target.IndexOf(existing);
                if (at != i)
                {
                    target.Move(at, i);
                }
            }

            node.Apply(item);
            Sync(node.Children, item.Children ?? [], depth + 1);
            node.IsExpanded = ShouldExpand(node, depth);
        }

        while (target.Count > items.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    // The current step opens by itself; anything the user opened or closed stays that way.
    private bool ShouldExpand(FlowTreeNode node, int depth)
    {
        if (node.Children.Count == 0)
        {
            return false;
        }

        if (_userExpanded.Contains(node.Key))
        {
            return true;
        }

        if (_userCollapsed.Contains(node.Key))
        {
            return false;
        }

        // R5.2.2: the spec's own row stays open, so its phases show under the open Spec step.
        return depth == 0
            ? node.Shape == FlowShape.Current
            : node.Kind == FlowTreeNodeKind.Spec || (node.Kind == FlowTreeNodeKind.Phase && node.Shape != FlowShape.Approved);
    }

    private void OnNodePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_applying || e.PropertyName != nameof(FlowTreeNode.IsExpanded) || sender is not FlowTreeNode node)
        {
            return;
        }

        (node.IsExpanded ? _userExpanded : _userCollapsed).Add(node.Key);
        (node.IsExpanded ? _userCollapsed : _userExpanded).Remove(node.Key);
    }
}
