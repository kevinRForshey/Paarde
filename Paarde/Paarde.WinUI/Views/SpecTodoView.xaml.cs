using System.ComponentModel;
using System.Windows.Input;

using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Paarde.Presentation.ViewModels;

using Windows.UI.Core;

using VirtualKey = Windows.System.VirtualKey;

namespace Paarde.WinUI.Views;

// specs/spec-todo T19: port of Paarde.Avalonia's SpecTodoView.
public sealed partial class SpecTodoView : Page
{
    public SpecTodoViewModel ViewModel
    {
        get;
    }

    public SpecTodoView()
    {
        ViewModel = App.GetService<SpecTodoViewModel>();
        InitializeComponent();

        // Preview (tunnelling), so the TreeView's own Space / arrow / Tab handling doesn't get there
        // first.
        ItemsTree.PreviewKeyDown += OnItemsTreePreviewKeyDown;

        // The view model is a singleton that outlives this page.
        Loaded += (_, _) =>
        {
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ViewModel.Checklist.PropertyChanged += OnChecklistPropertyChanged;
            UpdatePaneColumns();
        };
        Unloaded += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.Checklist.PropertyChanged -= OnChecklistPropertyChanged;
        };
    }

    // Pane widths to restore when a hidden pane comes back (the splitters change them).
    private GridLength _specFilesWidth = new(280);
    private GridLength _documentWidth = new(1, GridUnitType.Star);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecTodoViewModel.ShowSpecFiles) or nameof(SpecTodoViewModel.IsDocumentPaneVisible))
        {
            UpdatePaneColumns();
        }
    }

    private void OnChecklistPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SpecTodoChecklistViewModel.Editor))
        {
            return;
        }

        // Opening the editor focuses its title; closing it returns focus to the tree.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ViewModel.Checklist.Editor is not null)
            {
                EditorTitleBox.Focus(FocusState.Programmatic);
                EditorTitleBox.SelectAll();
            }
            else
            {
                ItemsTree.Focus(FocusState.Programmatic);
            }
        });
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

    // A click on a folder row opens or closes it; a file row opens through SelectedSpecNode.
    private void OnSpecFilesTreeItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is SpecFileNodeViewModel { IsFolder: true } folder)
        {
            folder.IsExpanded = !folder.IsExpanded;
        }
    }

    private void OnItemsTreePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var shift = IsDown(VirtualKey.Shift);
        var alt = IsDown(VirtualKey.Menu);
        var ctrl = IsDown(VirtualKey.Control);
        if (ctrl)
        {
            return;
        }

        var handled = (e.Key, shift, alt) switch
        {
            (VirtualKey.Space, false, false) => Execute(ViewModel.Checklist.ToggleCheckedCommand),
            (VirtualKey.F2, false, false) => Execute(ViewModel.Checklist.EditItemCommand),
            (VirtualKey.Delete, false, false) => Execute(ViewModel.Checklist.DeleteCommand),
            (VirtualKey.Enter, false, false) => Execute(ViewModel.OpenItemInExplorerCommand),
            (VirtualKey.Tab, false, false) => Execute(ViewModel.Checklist.IndentCommand),
            (VirtualKey.Tab, true, false) => Execute(ViewModel.Checklist.OutdentCommand),
            (VirtualKey.Up, false, true) => Execute(ViewModel.Checklist.MoveUpCommand),
            (VirtualKey.Down, false, true) => Execute(ViewModel.Checklist.MoveDownCommand),
            _ => false,
        };

        // Tab is always swallowed in the tree so it indents rather than moving focus away, even
        // when indenting isn't possible here.
        e.Handled = handled || e.Key == VirtualKey.Tab;
    }

    // A row's check box toggles through the view model once its click has finished. The toggle
    // rebuilds the tree, and doing that inside the check box's own two-way binding update tears the
    // row down mid-update, which crashes WinUI with no managed exception.
    private void OnItemCheckBoxClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SpecTodoItemViewModel row })
        {
            DispatcherQueue.TryEnqueue(() => ViewModel.Checklist.ToggleCheckedCommand.Execute(row));
        }
    }

    private void OnItemsTreeDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        // Ignore double-clicks on the checkbox or the expander chevron.
        for (var element = e.OriginalSource as DependencyObject; element is not null && element != ItemsTree;
             element = VisualTreeHelper.GetParent(element))
        {
            if (element is ToggleButton || element is FrameworkElement { Name: "ExpandCollapseChevron" })
            {
                return;
            }
        }

        Execute(ViewModel.OpenItemInExplorerCommand);
    }

    private void OnEditorTitleKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (ViewModel.Checklist.Editor is not { } editor)
        {
            return;
        }

        if (e.Key == VirtualKey.Enter)
        {
            Execute(editor.CommitCommand);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            Execute(editor.CancelCommand);
            e.Handled = true;
        }
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private static bool Execute(ICommand command)
    {
        if (!command.CanExecute(null))
        {
            return false;
        }

        command.Execute(null);
        return true;
    }
}
