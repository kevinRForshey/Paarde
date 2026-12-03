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
        Loaded += (_, _) => ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Unloaded += (_, _) => ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SpecTodoViewModel.Editor))
        {
            return;
        }

        // Opening the editor focuses its title; closing it returns focus to the tree.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ViewModel.Editor is not null)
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
            (VirtualKey.Space, false, false) => Execute(ViewModel.ToggleCheckedCommand),
            (VirtualKey.F2, false, false) => Execute(ViewModel.EditItemCommand),
            (VirtualKey.Delete, false, false) => Execute(ViewModel.DeleteCommand),
            (VirtualKey.Enter, false, false) => Execute(ViewModel.OpenItemInExplorerCommand),
            (VirtualKey.Tab, false, false) => Execute(ViewModel.IndentCommand),
            (VirtualKey.Tab, true, false) => Execute(ViewModel.OutdentCommand),
            (VirtualKey.Up, false, true) => Execute(ViewModel.MoveUpCommand),
            (VirtualKey.Down, false, true) => Execute(ViewModel.MoveDownCommand),
            _ => false,
        };

        // Tab is always swallowed in the tree so it indents rather than moving focus away, even
        // when indenting isn't possible here.
        e.Handled = handled || e.Key == VirtualKey.Tab;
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
        if (ViewModel.Editor is not { } editor)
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
