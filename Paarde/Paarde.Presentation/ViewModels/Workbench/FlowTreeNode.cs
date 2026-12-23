using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Paarde.Presentation.ViewModels.Workbench;

public enum FlowTreeNodeKind
{
    Step,
    Spec,
    Phase,
    Task,
    Check,
    File,
}

// specs/tool-window-shell R5.2: what a Flow tree row's marker shows. Each has its own shape and
// text in the view, so state is never told by colour alone (R8.5). usability-improvement T4's
// ShapeKind should reuse this (design §9).
public enum FlowShape
{
    NotStarted,
    Current,
    Done,
    Waiting,
    Blocked,
    Draft,
    Approved,
    Unchecked,
    Checked,
    Running,
    Passed,
    Failed,
    Changed,
}

// What a source says one row should look like; FlowTreeViewModel turns it into a FlowTreeNode,
// reusing the node with the same key so expansion and selection survive a rebuild.
public sealed record FlowTreeItem(
    string Key,
    FlowTreeNodeKind Kind,
    string Title,
    FlowShape Shape,
    string? Detail = null,
    string? ToolTip = null,
    ICommand? Activate = null,
    bool IsEnabled = true,
    IReadOnlyList<FlowTreeItem>? Children = null,
    string? TaskId = null);

public sealed partial class FlowTreeNode : ObservableObject
{
    public FlowTreeNode(string key, FlowTreeNodeKind kind)
    {
        Key = key;
        Kind = kind;
    }

    public string Key { get; }

    public FlowTreeNodeKind Kind { get; }

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    private string? detail;

    [ObservableProperty]
    private FlowShape shape;

    [ObservableProperty]
    private string toolTip = string.Empty;

    [ObservableProperty]
    private bool isExpanded;

    [ObservableProperty]
    private bool isSelected;

    // False for a blocked step; its tooltip says why (R5.2.1).
    [ObservableProperty]
    private bool isEnabled = true;

    [ObservableProperty]
    private ICommand? activateCommand;

    // specs/code-mode T21 (R9.1): an open task's ID, offered Edit code by hand; null otherwise.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTaskId))]
    private string? taskId;

    public bool HasTaskId => TaskId is not null;

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    // "Spec, current step, Design · 2/3": what a screen reader says for the row.
    public string AccessibleName => string.IsNullOrEmpty(ToolTip) ? Title : ToolTip;

    public ObservableCollection<FlowTreeNode> Children { get; } = [];

    partial void OnToolTipChanged(string value) => OnPropertyChanged(nameof(AccessibleName));

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(AccessibleName));

    internal void Apply(FlowTreeItem item)
    {
        Title = item.Title;
        Detail = item.Detail;
        Shape = item.Shape;
        ToolTip = item.ToolTip ?? item.Title;
        IsEnabled = item.IsEnabled;
        ActivateCommand = item.Activate;
        TaskId = item.TaskId;
    }
}
