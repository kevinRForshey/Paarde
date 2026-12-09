using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.SpecTodo;

namespace Paarde.Presentation.ViewModels;

// The ToDo page's checklist pane (specs/spec-todo R3-R5): the rows of the open spec, the view mode,
// filter and search, progress, row expansion, and the item commands (check, add, edit, delete,
// move, indent). SpecTodoViewModel owns the file and hands the parsed document in through Attach.
//
// Every mutation goes through Apply: run a SpecEditor operation, rebuild the rows from the
// document (specs are small; rebuilding avoids a diffing layer), then tell the page so it can
// update its pending state and auto-save.
public partial class SpecTodoChecklistViewModel : ObservableObject
{
    private readonly IDialogService _dialogService;
    private readonly Action _edited;
    private readonly Action _saveSettings;
    private readonly Action _saveSettingsSoon;
    private readonly Action _commandsChanged;
    private readonly SpecTodoRowBuilder _rowBuilder;
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);

    private SpecTodoWorkspaceState _state = new();
    private SpecDocument? _document;
    private SpecEditor? _editor;
    private string? _specPath;
    private bool _restoring;
    private bool _rebuilding;

    [ObservableProperty]
    private SpecTodoItemViewModel? selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHierarchyView), nameof(IsByKindView))]
    private SpecTodoViewMode viewMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll), nameof(IsFilterOpen), nameof(IsFilterDone))]
    private SpecTodoFilter filter;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private int doneCount;

    [ObservableProperty]
    private int totalCount;

    [ObservableProperty]
    private double progressPercent;

    [ObservableProperty]
    private string progressText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorOpen))]
    private SpecTodoItemEditorViewModel? editor;

    // 0-based source line of the selected item, for the document pane to scroll to and highlight;
    // -1 when nothing is selected or line numbers went stale after a structural edit.
    [ObservableProperty]
    private int selectedSourceLine = -1;

    // edited: an operation changed the document. saveSettings / saveSettingsSoon: a remembered
    // setting changed (expansion uses the second; it comes in bursts). commandsChanged: the
    // selection or the document changed, so the page's own commands may need re-evaluating.
    internal SpecTodoChecklistViewModel(IDialogService dialogService, Action edited, Action saveSettings, Action saveSettingsSoon, Action commandsChanged)
    {
        _dialogService = dialogService;
        _edited = edited;
        _saveSettings = saveSettings;
        _saveSettingsSoon = saveSettingsSoon;
        _commandsChanged = commandsChanged;
        _rowBuilder = new SpecTodoRowBuilder(Toggle, OnRowExpandedChanged);
    }

    // What the tree binds to, already filtered and (in By-Kind view) grouped.
    public ObservableCollection<SpecTodoItemViewModel> RootItems { get; } = new();

    public bool IsEditorOpen => Editor is not null;

    public bool IsHierarchyView
    {
        get => ViewMode == SpecTodoViewMode.Hierarchy;
        set => SetIf(value, () => ViewMode = SpecTodoViewMode.Hierarchy);
    }

    public bool IsByKindView
    {
        get => ViewMode == SpecTodoViewMode.ByKind;
        set => SetIf(value, () => ViewMode = SpecTodoViewMode.ByKind);
    }

    public bool IsFilterAll
    {
        get => Filter == SpecTodoFilter.All;
        set => SetIf(value, () => Filter = SpecTodoFilter.All);
    }

    public bool IsFilterOpen
    {
        get => Filter == SpecTodoFilter.Open;
        set => SetIf(value, () => Filter = SpecTodoFilter.Open);
    }

    public bool IsFilterDone
    {
        get => Filter == SpecTodoFilter.Done;
        set => SetIf(value, () => Filter = SpecTodoFilter.Done);
    }

    // A radio button's IsChecked: only the one turned on changes the setting.
    private static void SetIf(bool value, Action set)
    {
        if (value)
        {
            set();
        }
    }

    // ---------------------------------------------------------------- page hooks

    // A working directory's remembered view mode and filter; the search starts empty.
    internal void Restore(SpecTodoWorkspaceState state)
    {
        _state = state;
        _restoring = true;
        try
        {
            Filter = state.Filter;
            ViewMode = state.ViewMode;
            SearchText = string.Empty;
        }
        finally
        {
            _restoring = false;
        }
    }

    // A different spec (or none) is open: load the rows it had collapsed (R3.8).
    internal void UseSpec(string? specPath)
    {
        _specPath = specPath;
        _collapsed.Clear();
        var prefix = CollapsedPrefix;
        foreach (var key in _state.CollapsedKeys.Where(k => specPath is not null && k.StartsWith(prefix, StringComparison.Ordinal)))
        {
            _collapsed.Add(key[prefix.Length..]);
        }
    }

    // A freshly read document (or none): close the item editor and rebuild every row.
    internal void Attach(SpecDocument? document, SpecEditor? editor, string? selectKey)
    {
        _document = document;
        _editor = editor;
        Editor = null;
        Rebuild(null, selectKey);
    }

    // The document changed outside Apply (the flow ticked tasks off).
    internal void Refresh() => Rebuild(SelectedItem?.Item, null);

    // ---------------------------------------------------------------- rows (R3)

    private void Rebuild(SpecItem? selectItem, string? selectKey)
    {
        _rebuilding = true;
        try
        {
            RootItems.Clear();
            SpecTodoItemViewModel? toSelect = null;

            if (_document is not null)
            {
                foreach (var row in _rowBuilder.Build(_document, new SpecTodoRowQuery(ViewMode, Filter, SearchText), _collapsed))
                {
                    RootItems.Add(row);
                }

                var all = AllRows().Where(r => !r.IsGroupHeader).ToList();
                toSelect = selectItem is not null
                    ? all.FirstOrDefault(r => ReferenceEquals(r.Item, selectItem))
                    : selectKey is not null ? all.FirstOrDefault(r => r.Key == selectKey) : null;
            }

            SelectedItem = toSelect;
            UpdateProgress();
        }
        finally
        {
            _rebuilding = false;
        }

        NotifyCommands();
    }

    private IEnumerable<SpecTodoItemViewModel> AllRows() => RootItems.SelectMany(r => r.SelfAndDescendants());

    private void UpdateProgress()
    {
        var (done, total) = _document?.Progress() ?? (0, 0);
        DoneCount = done;
        TotalCount = total;
        ProgressPercent = total == 0 ? 0 : Math.Round(done * 100.0 / total);
        ProgressText = _document is null ? string.Empty : string.Format("SpecTodo_Progress".Resolve(), done, total, (int)ProgressPercent);
    }

    partial void OnFilterChanged(SpecTodoFilter value)
    {
        if (!_restoring)
        {
            _state.Filter = value;
            _saveSettings();
            Refresh();
        }
    }

    partial void OnViewModeChanged(SpecTodoViewMode value)
    {
        if (!_restoring)
        {
            _state.ViewMode = value;
            _saveSettings();
            Refresh();
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_restoring)
        {
            Refresh();
        }
    }

    partial void OnSelectedItemChanged(SpecTodoItemViewModel? value)
    {
        SelectedSourceLine = value is { CanLocate: true, Item: { } item } ? item.SourceLine : -1;
        if (!_rebuilding)
        {
            NotifyCommands();
        }
    }

    // ---------------------------------------------------------------- expansion (R3.8)

    private void OnRowExpandedChanged(SpecTodoItemViewModel row, bool expanded)
    {
        if (expanded)
        {
            _collapsed.Remove(row.Key);
        }
        else
        {
            _collapsed.Add(row.Key);
        }

        SaveCollapsedKeys();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void ExpandAll()
    {
        _collapsed.Clear();
        foreach (var row in AllRows().Where(r => r.HasChildren))
        {
            row.SetExpandedSilently(true);
        }

        SaveCollapsedKeys();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void CollapseAll()
    {
        foreach (var row in AllRows().Where(r => r.HasChildren))
        {
            _collapsed.Add(row.Key);
            row.SetExpandedSilently(false);
        }

        SaveCollapsedKeys();
    }

    // Keys are stored as "<specPath>|<row key>" so one directory remembers several specs.
    private string CollapsedPrefix => (_specPath ?? string.Empty) + "|";

    private void SaveCollapsedKeys()
    {
        if (_specPath is null)
        {
            return;
        }

        var prefix = CollapsedPrefix;
        _state.CollapsedKeys.RemoveAll(k => k.StartsWith(prefix, StringComparison.Ordinal));
        _state.CollapsedKeys.AddRange(_collapsed.Order(StringComparer.Ordinal).Select(k => prefix + k));
        _saveSettingsSoon();
    }

    // ---------------------------------------------------------------- checking (R4)

    private void Toggle(SpecTodoItemViewModel row)
    {
        if (row.Item is { } item)
        {
            var done = item.Status != SpecItemStatus.Done;
            Apply(e => e.SetChecked(item, done));
        }
    }

    [RelayCommand]
    private void ToggleChecked(SpecTodoItemViewModel? row)
    {
        row ??= SelectedItem;
        if (row is not null)
        {
            Toggle(row);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MarkDone() => Apply(e => e.SetChecked(SelectedItem!.Item!, true));

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void MarkNotDone() => Apply(e => e.SetChecked(SelectedItem!.Item!, false));

    // ---------------------------------------------------------------- editing (R5)

    // select picks the row to select afterwards (read after op runs); null keeps the selection.
    private void Apply(Func<SpecEditor, bool> op, Func<SpecItem?>? select = null)
    {
        if (_editor is null || !op(_editor))
        {
            return;
        }

        Rebuild(select?.Invoke() ?? SelectedItem?.Item, null);
        _edited();
    }

    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private void AddItem()
    {
        var anchor = SelectedItem?.Item;
        var kind = anchor?.Kind
            ?? (_document!.Root.ChildItems.Any(i => i.IsHeading) ? SpecItemKind.Section : SpecItemKind.Task);
        OpenEditor(SpecTodoEditorMode.AddSibling, string.Empty, kind, anchor?.IsHeading ?? false, canChooseHeading: false, ed =>
        {
            SpecItem? created = null;
            Apply(e => (created = e.AddSibling(anchor, ed.Title, ed.Kind)) is not null, () => created);
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void AddChild()
    {
        var parent = SelectedItem!.Item!;
        var canChooseHeading = SpecEditor.CanAddChildAsHeading(parent);
        var kind = parent.IsCheckbox ? SpecItemKind.Subtask : SpecItemKind.Task;
        OpenEditor(SpecTodoEditorMode.AddChild, string.Empty, kind, asHeading: false, canChooseHeading, ed =>
        {
            SpecItem? created = null;
            Apply(e => (created = e.AddChild(parent, ed.Title, ed.Kind, ed.AsHeading && canChooseHeading)) is not null, () => created);
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void EditItem()
    {
        var item = SelectedItem!.Item!;
        OpenEditor(SpecTodoEditorMode.Edit, item.Title, item.Kind, item.IsHeading, canChooseHeading: false, ed =>
        {
            // Non-short-circuit: both may apply.
            Apply(e => e.Rename(item, ed.Title) | e.SetKind(item, ed.Kind), () => item);
        });
    }

    private void OpenEditor(SpecTodoEditorMode mode, string title, SpecItemKind kind, bool asHeading, bool canChooseHeading, Action<SpecTodoItemEditorViewModel> commit) =>
        Editor = new SpecTodoItemEditorViewModel(
            mode,
            title,
            kind,
            asHeading,
            canChooseHeading,
            commit: ed =>
            {
                commit(ed);
                Editor = null;
                return true;
            },
            cancel: () => Editor = null);

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private async Task DeleteAsync()
    {
        var item = SelectedItem!.Item!;
        var below = item.Descendants().Count(d => !ReferenceEquals(d, item));
        var message = below == 0
            ? string.Format("SpecTodo_DeleteMessage".Resolve(), item.Title)
            : string.Format("SpecTodo_DeleteMessageWithChildren".Resolve(), item.Title, below);
        if (!await _dialogService.ConfirmAsync("SpecTodo_DeleteTitle".Resolve(), message, "SpecTodo_Delete".Resolve(), "SpecTodo_Cancel".Resolve()))
        {
            return;
        }

        // Select a neighbour so keyboard deletion can continue down the list.
        var siblings = (item.Parent ?? _document!.Root).ChildItems.ToList();
        var index = siblings.IndexOf(item);
        var neighbour = index + 1 < siblings.Count ? siblings[index + 1]
            : index > 0 ? siblings[index - 1]
            : item.Parent?.Parent is not null ? item.Parent : null;

        Apply(
            e =>
            {
                e.Delete(item);
                return true;
            },
            () => neighbour);
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Apply(e => e.Move(SelectedItem!.Item!, up: true));

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Apply(e => e.Move(SelectedItem!.Item!, up: false));

    [RelayCommand(CanExecute = nameof(CanIndent))]
    private void Indent() => Apply(e => e.Indent(SelectedItem!.Item!));

    [RelayCommand(CanExecute = nameof(CanOutdent))]
    private void Outdent() => Apply(e => e.Outdent(SelectedItem!.Item!));

    private bool CanUseDocument() => _editor is not null;

    private bool HasSelectedItem() => _editor is not null && SelectedItem?.Item is not null;

    private bool CanMoveUp() => HasSelectedItem() && _editor!.CanMove(SelectedItem!.Item!, up: true);

    private bool CanMoveDown() => HasSelectedItem() && _editor!.CanMove(SelectedItem!.Item!, up: false);

    private bool CanIndent() => HasSelectedItem() && _editor!.CanIndent(SelectedItem!.Item!);

    private bool CanOutdent() => HasSelectedItem() && _editor!.CanOutdent(SelectedItem!.Item!);

    private void NotifyCommands()
    {
        IRelayCommand[] commands =
        [
            MarkDoneCommand, MarkNotDoneCommand, AddItemCommand, AddChildCommand, EditItemCommand,
            DeleteCommand, MoveUpCommand, MoveDownCommand, IndentCommand, OutdentCommand,
            ExpandAllCommand, CollapseAllCommand,
        ];
        foreach (var command in commands)
        {
            command.NotifyCanExecuteChanged();
        }

        _commandsChanged();
    }
}
