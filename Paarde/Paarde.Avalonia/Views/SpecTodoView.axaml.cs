using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

public partial class SpecTodoView : UserControl
{
    public SpecTodoViewModel ViewModel
    {
        get;
    }

    // Pane widths to restore when a hidden pane comes back (the splitters change them).
    private GridLength _specFilesWidth = new(280);
    private GridLength _documentWidth = new(1, GridUnitType.Star);

    public SpecTodoView()
    {
        ViewModel = App.GetService<SpecTodoViewModel>();
        DataContext = ViewModel;
        InitializeComponent();

        // Tunnel, so the TreeView's own Space / arrow / Tab handling doesn't get there first.
        ItemsTree.AddHandler(KeyDownEvent, OnItemsTreeKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPageKeyDown, RoutingStrategies.Tunnel);
    }

    // The view model is a singleton that outlives this (transient) view.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.Checklist.PropertyChanged += OnChecklistPropertyChanged;
        UpdatePaneColumns();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.Checklist.PropertyChanged -= OnChecklistPropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SpecTodoViewModel.ShowSpecFiles):
            case nameof(SpecTodoViewModel.IsDocumentPaneVisible):
                UpdatePaneColumns();
                break;
        }
    }

    private void OnChecklistPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SpecTodoChecklistViewModel.Editor) when ViewModel.Checklist.Editor is not null:
                Dispatcher.UIThread.Post(() => EditorTitleBox.Focus(), DispatcherPriority.Input);
                break;

            // Closing the editor, or a rebuild after an edit, would otherwise leave focus nowhere.
            case nameof(SpecTodoChecklistViewModel.Editor):
                Dispatcher.UIThread.Post(() => ItemsTree.Focus(), DispatcherPriority.Input);
                break;
        }
    }

    // A hidden pane's column collapses to nothing so the others take its room.
    private void UpdatePaneColumns()
    {
        _specFilesWidth = SetColumn(BodyGrid.ColumnDefinitions[0], ViewModel.ShowSpecFiles, _specFilesWidth);
        _documentWidth = SetColumn(ContentGrid.ColumnDefinitions[2], ViewModel.IsDocumentPaneVisible, _documentWidth);
    }

    private static GridLength SetColumn(ColumnDefinition column, bool visible, GridLength saved)
    {
        var hidden = column.Width.IsAbsolute && column.Width.Value == 0;
        if (visible && hidden)
        {
            column.Width = saved;
        }
        else if (!visible && !hidden)
        {
            saved = column.Width;
            column.Width = new GridLength(0);
        }

        return saved;
    }

    private void OnPageKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers == KeyModifiers.Control)
        {
            Execute(ViewModel.SaveCommand);
            e.Handled = true;
        }
    }

    private void OnItemsTreeKeyDown(object? sender, KeyEventArgs e)
    {
        var handled = (e.Key, e.KeyModifiers) switch
        {
            (Key.Space, KeyModifiers.None) => Execute(ViewModel.Checklist.ToggleCheckedCommand),
            (Key.F2, KeyModifiers.None) => Execute(ViewModel.Checklist.EditItemCommand),
            (Key.Delete, KeyModifiers.None) => Execute(ViewModel.Checklist.DeleteCommand),
            (Key.Enter, KeyModifiers.None) => Execute(ViewModel.OpenItemInExplorerCommand),
            (Key.Tab, KeyModifiers.None) => Execute(ViewModel.Checklist.IndentCommand),
            (Key.Tab, KeyModifiers.Shift) => Execute(ViewModel.Checklist.OutdentCommand),
            (Key.Up, KeyModifiers.Alt) => Execute(ViewModel.Checklist.MoveUpCommand),
            (Key.Down, KeyModifiers.Alt) => Execute(ViewModel.Checklist.MoveDownCommand),
            _ => false,
        };

        // Tab is always swallowed in the tree so it indents rather than moving focus away, even
        // when indenting isn't possible here.
        e.Handled = handled || e.Key == Key.Tab;
        if (handled)
        {
            Dispatcher.UIThread.Post(() => ItemsTree.Focus(), DispatcherPriority.Input);
        }
    }

    private void OnItemsTreeDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Ignore double-clicks on the checkbox or the expander chevron.
        if (e.Source is Visual source && source.FindAncestorOfType<CheckBox>(includeSelf: true) is null
            && source.FindAncestorOfType<ToggleButton>(includeSelf: true) is null)
        {
            Execute(ViewModel.OpenItemInExplorerCommand);
        }
    }

    private void OnEditorTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel.Checklist.Editor is not { } editor)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            Execute(editor.CommitCommand);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Execute(editor.CancelCommand);
            e.Handled = true;
        }
    }

    private static bool Execute(System.Windows.Input.ICommand command)
    {
        if (!command.CanExecute(null))
        {
            return false;
        }

        command.Execute(null);
        return true;
    }
}
