using System.ComponentModel;
using System.Windows.Input;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.System;

using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;
using Paarde.WinUI.ViewModels;
using Paarde.WinUI.Views.Workbench;

namespace Paarde.WinUI.Views;

public sealed partial class ShellView : UserControl
{
    // PalettePopupBorderStyle's Width in ShellView.xaml, and the tab switcher's.
    private const double PalettePopupWidth = 480;
    private const double SwitcherPopupWidth = 280;

    // WorkbenchGrid's and CentreGrid's sized definitions (see ShellView.xaml).
    private const int LeftColumn = 1;
    private const int RightColumn = 5;
    private const int BottomRow = 2;

    // One view per side-window content view model, kept so a window reopens as it was (design §5).
    private readonly Dictionary<object, FrameworkElement> _toolWindowViews = [];

    public ShellViewModel ViewModel
    {
        get;
    }

    public ShellView()
    {
        ViewModel = App.GetService<ShellViewModel>();
        InitializeComponent();

        // R6.2: the step tab hosts the flow's frame; pages outside the flow open as tabs.
        StatusBarView.ViewModel = ViewModel;
        CentreHost.Shell = ViewModel;
        CentreHost.Documents = ViewModel.Documents;
        ViewModel.NavigationService.Frame = CentreHost.StepView.Frame;
        ViewModel.NavigationService.Documents = ViewModel.Documents;

        // T22 (R2.2): "Explorer" without a file is the Project tool window; the page is retired.
        ViewModel.Documents.ToolWindowRequested += ViewModel.Layout.Open;

        // R2.1: the strips list the catalog's windows; the sides show the open one.
        LeftStrip.TopItems = ViewModel.Layout.LeftTop;
        LeftStrip.BottomItems = ViewModel.Layout.LeftBottom;
        RightStrip.TopItems = ViewModel.Layout.RightStrip;
        ShowSide(LeftFrame, ViewModel.Layout.Left);
        ShowSide(RightFrame, ViewModel.Layout.Right);

        // R3.2: the sides and the bottom panel take their saved sizes, and a splitter drag saves.
        ViewModel.Layout.PropertyChanged += OnLayoutPropertyChanged;
        ApplyLayoutSizes();
        SizeChanged += (_, e) => ViewModel.Layout.WindowHeight = e.NewSize.Height;
        foreach (var splitter in new UIElement[] { LeftSplitter, RightSplitter, BottomSplitter })
        {
            // handledEventsToo: the splitter handles its own manipulation.
            splitter.AddHandler(ManipulationCompletedEvent, new ManipulationCompletedEventHandler(OnSplitterDragCompleted), true);
        }

        // R3.1: Esc in a tool window hands the keyboard back to the centre.
        LeftFrame.EscapePressed += OnToolWindowEscapePressed;
        RightFrame.EscapePressed += OnToolWindowEscapePressed;
        Bottom.EscapePressed += OnToolWindowEscapePressed;

        // Centre each popup and move keyboard focus into its query box the moment it opens -
        // nothing else in the popup would take it.
        ViewModel.QuickOpenViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.QuickOpenViewModel.IsOpen, QuickOpenPopup, QuickOpenQueryBox);
        ViewModel.CommandPaletteViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.CommandPaletteViewModel.IsOpen, CommandPalettePopup, CommandPaletteQueryBox);
        ViewModel.SymbolQuickPickViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.SymbolQuickPickViewModel.IsOpen, SymbolQuickPickPopup, SymbolQuickPickQueryBox);
        ViewModel.Documents.PropertyChanged += OnDocumentsPropertyChanged;

        AddShellShortcuts();

        // T21: Ctrl+Tab switches centre tabs. PreviewKeyDown, because the editor, trees and tab
        // strip all take Tab themselves; releasing Ctrl commits (handledEventsToo, as the focused
        // control may have handled the key-up).
        PreviewKeyDown += OnShellPreviewKeyDown;
        AddHandler(KeyUpEvent, new KeyEventHandler(OnShellKeyUp), true);
    }

    // The toolbar, for MainWindow's title bar regions (R1.1).
    public MainToolbar ToolbarView => Toolbar;

    private void OnShellPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Tab || !IsDown(VirtualKey.Control))
        {
            return;
        }

        var documents = ViewModel.Documents;
        if (documents.IsSwitcherOpen)
        {
            documents.AdvanceSwitcher();
        }
        else
        {
            documents.OpenSwitcher();
        }

        e.Handled = true;
    }

    private void OnShellKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl
            && ViewModel.Documents.IsSwitcherOpen)
        {
            ViewModel.Documents.CommitSwitcher();
            CentreHost.FocusSelectedTab();
        }
    }

    private static bool IsDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OnDocumentsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkbenchDocumentsViewModel.IsSwitcherOpen) && ViewModel.Documents.IsSwitcherOpen)
        {
            TabSwitcherPopup.HorizontalOffset = Math.Max(0, (ActualWidth - SwitcherPopupWidth) / 2);
            TabSwitcherPopup.VerticalOffset = 48;
        }
    }

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WorkbenchLayoutViewModel.Left):
                ShowSide(LeftFrame, ViewModel.Layout.Left);
                break;
            case nameof(WorkbenchLayoutViewModel.Right):
                ShowSide(RightFrame, ViewModel.Layout.Right);
                break;
            case nameof(WorkbenchLayoutViewModel.LeftWidth):
            case nameof(WorkbenchLayoutViewModel.RightWidth):
            case nameof(WorkbenchLayoutViewModel.BottomHeight):
            case nameof(WorkbenchLayoutViewModel.IsLeftOpen):
            case nameof(WorkbenchLayoutViewModel.IsRightOpen):
            case nameof(WorkbenchLayoutViewModel.IsBottomOpen):
                ApplyLayoutSizes();
                break;
        }
    }

    private void ShowSide(ToolWindowFrame frame, ToolWindowViewModel? window)
    {
        frame.Header = window?.Title;
        frame.HideCommand = window?.ToggleCommand;
        frame.Body = window?.Content is { } content ? ViewFor(content) : null;
    }

    // What each side window's content view model shows as (Avalonia: ShellView's DataTemplates).
    private FrameworkElement? ViewFor(object content)
    {
        if (_toolWindowViews.TryGetValue(content, out var view))
        {
            return view;
        }

        view = content switch
        {
            FlowTreeViewModel => new FlowToolWindow(),
            ExplorerTreeViewModel => new ProjectToolWindow(),
            SpecTodoViewModel => new SpecFilesToolWindow(),
            GitViewModel => new GitView(),
            AssistantPanelViewModel assistant => new AssistantPanelControl { ViewModel = assistant },
            _ => null,
        };

        if (view is not null)
        {
            _toolWindowViews[content] = view;
        }

        return view;
    }

    // A closed side takes no room; an open one gets its saved size.
    private void ApplyLayoutSizes()
    {
        var layout = ViewModel.Layout;
        WorkbenchGrid.ColumnDefinitions[LeftColumn].Width = new GridLength(layout.IsLeftOpen ? layout.LeftWidth : 0);
        WorkbenchGrid.ColumnDefinitions[RightColumn].Width = new GridLength(layout.IsRightOpen ? layout.RightWidth : 0);
        CentreGrid.RowDefinitions[BottomRow].Height = new GridLength(layout.IsBottomOpen ? layout.BottomHeight : 0);
    }

    // The layout clamps what the splitter set (R3.2) and saves it; ApplyLayoutSizes then shows
    // the clamped size.
    private void OnSplitterDragCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        var layout = ViewModel.Layout;
        if (ReferenceEquals(sender, LeftSplitter))
        {
            layout.LeftWidth = WorkbenchGrid.ColumnDefinitions[LeftColumn].ActualWidth;
        }
        else if (ReferenceEquals(sender, RightSplitter))
        {
            layout.RightWidth = WorkbenchGrid.ColumnDefinitions[RightColumn].ActualWidth;
        }
        else if (ReferenceEquals(sender, BottomSplitter))
        {
            layout.BottomHeight = CentreGrid.RowDefinitions[BottomRow].ActualHeight;
        }

        ApplyLayoutSizes();
    }

    private void OnToolWindowEscapePressed(object? sender, EventArgs e) => CentreHost.FocusSelectedTab();

    // R5.8 (T16): every shell-wide gesture comes from ShellShortcuts. Accelerators on the shell's
    // root have global scope and see a key after the focused control, so a box that handles
    // Ctrl+Enter itself wins.
    private void AddShellShortcuts()
    {
        foreach (var shortcut in ShellShortcuts.All)
        {
            if (CommandFor(shortcut.CommandId) is not { } command)
            {
                continue;
            }

            var accelerator = new KeyboardAccelerator
            {
                Key = ToVirtualKey(shortcut.Key),
                Modifiers = ToModifiers(shortcut.Modifiers),
            };
            accelerator.Invoked += (_, args) =>
            {
                if (command.CanExecute(null))
                {
                    command.Execute(null);
                }

                args.Handled = true;
            };
            KeyboardAccelerators.Add(accelerator);
        }
    }

    private ICommand? CommandFor(string commandId)
    {
        switch (commandId)
        {
            case ShellShortcuts.QuickOpen:
                return ViewModel.QuickOpenViewModel.OpenCommand;
            case ShellShortcuts.CommandPalette:
                return ViewModel.CommandPaletteViewModel.OpenCommand;
            case ShellShortcuts.GoToSymbol:
                return ViewModel.SymbolQuickPickViewModel.OpenCommand;

            // Epic 35 R2.4: Next only fires a primary that just navigates, never one that applies,
            // commits or pushes.
            case ShellShortcuts.NextStep:
                return ViewModel.FlowFooter.NextStepCommand;
            case ShellShortcuts.PreviousStep:
                return ViewModel.FlowFooter.PreviousStepCommand;

            // specs/ease-of-use R8.1: only when the page marks its primary keyboard-safe.
            case ShellShortcuts.RunPrimary:
                return ViewModel.FlowFooter.RunPrimaryFromKeyboardCommand;
        }

        // Alt+1…5 go through the step's own command, so a blocked step stays blocked as for a click.
        for (var number = 1; number <= ViewModel.FlowRail.Steps.Count; number++)
        {
            if (commandId == ShellShortcuts.Step(number))
            {
                return ViewModel.FlowRail.Steps[number - 1].GoCommand;
            }
        }

        return ViewModel.Layout.Windows.FirstOrDefault(w => ShellShortcuts.ToolWindow(w.Id) == commandId)?.ToggleCommand;
    }

    // ShellShortcuts names keys as Avalonia does: D0-D9 for the digit row.
    private static VirtualKey ToVirtualKey(string key) =>
        key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])
            ? VirtualKey.Number0 + (key[1] - '0')
            : Enum.Parse<VirtualKey>(key);

    private static VirtualKeyModifiers ToModifiers(ShellModifiers modifiers) =>
        (modifiers.HasFlag(ShellModifiers.Control) ? VirtualKeyModifiers.Control : VirtualKeyModifiers.None)
        | (modifiers.HasFlag(ShellModifiers.Shift) ? VirtualKeyModifiers.Shift : VirtualKeyModifiers.None)
        | (modifiers.HasFlag(ShellModifiers.Alt) ? VirtualKeyModifiers.Menu : VirtualKeyModifiers.None);

    private void OnPalettePopupPropertyChanged(PropertyChangedEventArgs e, bool isOpen, Popup popup, TextBox queryBox)
    {
        if (e.PropertyName != nameof(QuickOpenViewModel.IsOpen) || !isOpen)
        {
            return;
        }

        // The popup's origin is row 1's top-left; its Border has a fixed width.
        popup.HorizontalOffset = Math.Max(0, (ActualWidth - PalettePopupWidth) / 2);
        popup.VerticalOffset = 8;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => queryBox.Focus(FocusState.Programmatic));
    }

    private void OnQuickOpenQueryBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e) =>
        e.Handled = HandlePaletteKey(
            e.Key,
            QuickOpenResultsList,
            ViewModel.QuickOpenViewModel.CloseCommand,
            ViewModel.QuickOpenViewModel.ActivateSelectedCommand);

    private void OnQuickOpenResultDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) =>
        ViewModel.QuickOpenViewModel.ActivateSelectedCommand.Execute(null);

    private void OnCommandPaletteQueryBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e) =>
        e.Handled = HandlePaletteKey(
            e.Key,
            CommandPaletteResultsList,
            ViewModel.CommandPaletteViewModel.CloseCommand,
            ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand);

    private void OnCommandPaletteResultDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) =>
        ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand.Execute(null);

    private void OnSymbolQuickPickQueryBoxPreviewKeyDown(object sender, KeyRoutedEventArgs e) =>
        e.Handled = HandlePaletteKey(
            e.Key,
            SymbolQuickPickResultsList,
            ViewModel.SymbolQuickPickViewModel.CloseCommand,
            ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand);

    private void OnSymbolQuickPickResultDoubleTapped(object sender, DoubleTappedRoutedEventArgs e) =>
        ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand.Execute(null);

    // Up/Down move the ListView's own selection (which SelectedResult is two-way bound to),
    // same as Avalonia's MoveListBoxSelection. PreviewKeyDown because the TextBox handles Up/Down
    // itself before KeyDown.
    private static bool HandlePaletteKey(VirtualKey key, ListView resultsList, ICommand close, ICommand activate)
    {
        switch (key)
        {
            case VirtualKey.Escape:
                close.Execute(null);
                return true;

            case VirtualKey.Enter:
                activate.Execute(null);
                return true;

            case VirtualKey.Down:
                MoveListSelection(resultsList, 1);
                return true;

            case VirtualKey.Up:
                MoveListSelection(resultsList, -1);
                return true;

            default:
                return false;
        }
    }

    private static void MoveListSelection(ListView listView, int delta)
    {
        var count = listView.Items.Count;
        if (count == 0)
        {
            return;
        }

        var currentIndex = listView.SelectedIndex < 0 ? -1 : listView.SelectedIndex;
        listView.SelectedIndex = ((currentIndex + delta) % count + count) % count;
        listView.ScrollIntoView(listView.SelectedItem);
    }

}
