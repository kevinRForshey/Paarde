using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Core.SpecTodo;

namespace Paarde.Presentation.ViewModels;

// One row of the Spec ToDo tree (specs/spec-todo design). A thin view over one SpecItem: rows are
// rebuilt from the document after every edit, so a row never holds state the model doesn't,
// except IsExpanded, which is mirrored into the page's collapsed-key set through a callback.
// Group-by-Kind headers are rows with Item == null.
public partial class SpecTodoItemViewModel : ObservableObject
{
    private readonly Action<SpecTodoItemViewModel>? _toggle;
    private readonly Action<SpecTodoItemViewModel, bool>? _expandedChanged;

    [ObservableProperty]
    private bool isExpanded;

    private SpecTodoItemViewModel(
        SpecItem? item,
        string key,
        string title,
        Action<SpecTodoItemViewModel>? toggle,
        Action<SpecTodoItemViewModel, bool>? expandedChanged)
    {
        Item = item;
        Key = key;
        Title = title;
        _toggle = toggle;
        _expandedChanged = expandedChanged;
    }

    public static SpecTodoItemViewModel ForItem(
        SpecItem item,
        bool showPath,
        Action<SpecTodoItemViewModel> toggle,
        Action<SpecTodoItemViewModel, bool> expandedChanged) =>
        new(item, item.Key, item.Title, toggle, expandedChanged)
        {
            PathText = showPath ? string.Join(" › ", item.Path().Select(p => p.Title)) : string.Empty,
        };

    public static SpecTodoItemViewModel ForGroup(
        SpecItemKind kind,
        int done,
        int total,
        Action<SpecTodoItemViewModel, bool> expandedChanged) =>
        new(null, GroupKey(kind), kind.PluralName(), toggle: null, expandedChanged)
        {
            GroupCounterText = total > 0 ? $"{done}/{total}" : string.Empty,
        };

    public static string GroupKey(SpecItemKind kind) => "group:" + kind;

    public SpecItem? Item { get; }

    public string Key { get; }

    public string Title { get; }

    public bool IsGroupHeader => Item is null;

    public string KindName => Item?.Kind.DisplayName() ?? string.Empty;

    // A short label for the kind badge; empty on group headers, whose title already names the kind.
    public string KindBadge => Item?.Kind.DisplayName() ?? string.Empty;

    public SpecItemStatus Status => Item?.Status ?? SpecItemStatus.None;

    public bool IsDone => Status == SpecItemStatus.Done;

    public bool IsModified => Item?.Modified ?? false;

    // Three-state display of Status (R3.4). Setting it - whatever the value - toggles the item
    // through the page view model: a click on a partially-done group means "check all", which the
    // CheckBox's own null -> false transition wouldn't give.
    public bool? IsChecked
    {
        get => Status switch
        {
            SpecItemStatus.Done => true,
            SpecItemStatus.Partial => null,
            _ => false,
        };
        set
        {
            _toggle?.Invoke(this);

            // Re-sync the control in case the toggle changed nothing.
            OnPropertyChanged();
        }
    }

    // "done/total" over the item's checkable descendants; empty for leaves.
    public string CounterText
    {
        get
        {
            if (Item is null)
            {
                return GroupCounterText;
            }

            var below = Item.CheckableItems().Where(i => !ReferenceEquals(i, Item)).ToList();
            return below.Count == 0 ? string.Empty : $"{below.Count(i => i.Checked == true)}/{below.Count}";
        }
    }

    private string GroupCounterText { get; init; } = string.Empty;

    // Parent path, shown as secondary text in the By-Kind view (R3.2).
    public string PathText { get; private init; } = string.Empty;

    public bool HasPathText => PathText.Length > 0;

    // New or moved items have no reliable line until saved (R3.9).
    public bool CanLocate { get; internal set; }

    public ObservableCollection<SpecTodoItemViewModel> Children { get; } = new();

    public bool HasChildren => Children.Count > 0;

    // Set by the builder without reporting back to the page (initial state, search expansion).
    internal void SetExpandedSilently(bool value)
    {
        if (IsExpanded == value)
        {
            return;
        }

        _suppressExpandedCallback = true;
        try
        {
            IsExpanded = value;
        }
        finally
        {
            _suppressExpandedCallback = false;
        }
    }

    private bool _suppressExpandedCallback;

    partial void OnIsExpandedChanged(bool value)
    {
        if (!_suppressExpandedCallback)
        {
            _expandedChanged?.Invoke(this, value);
        }
    }

    public IEnumerable<SpecTodoItemViewModel> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var d in child.SelfAndDescendants())
            {
                yield return d;
            }
        }
    }
}
