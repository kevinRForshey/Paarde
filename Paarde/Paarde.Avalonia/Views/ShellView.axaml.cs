using System.ComponentModel;
using System.Windows.Input;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using Paarde.Avalonia.Controls;
using Paarde.Avalonia.ViewModels;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views;

public partial class ShellView : UserControl
{
    // WorkbenchGrid's and CentreGrid's sized definitions (see ShellView.axaml).
    private const int LeftColumn = 1;
    private const int RightColumn = 5;
    private const int BottomRow = 2;

    public ShellViewModel ViewModel
    {
        get;
    }

    public ShellView()
    {
        ViewModel = App.GetService<ShellViewModel>();
        InitializeComponent();

        // The toolbar, the centre host and the step view each get their own view model before the
        // shell gets its: set the other way round, they'd inherit the wrong one for a moment and
        // their compiled bindings would throw casts (caught by Avalonia, but a debugger stops).
        // R6.2: the step tab hosts the flow's frame; pages outside the flow open as tabs.
        CentreHost.StepView.DataContext = ViewModel;
        CentreHost.DataContext = ViewModel.Documents;
        Toolbar.DataContext = ViewModel.Toolbar;
        DataContext = ViewModel;
        CentreHost.Shell = ViewModel;
        ViewModel.NavigationService.Frame = CentreHost.StepView.Frame;
        ViewModel.NavigationService.Documents = ViewModel.Documents;

        // T22 (R2.2): "Explorer" without a file is the Project tool window; the page is retired.
        ViewModel.Documents.ToolWindowRequested += ViewModel.Layout.Open;

        // R3.2: the sides and the bottom panel take their saved sizes, and a splitter drag saves.
        ViewModel.Layout.PropertyChanged += OnLayoutPropertyChanged;
        ApplyLayoutSizes();
        SizeChanged += (_, e) => ViewModel.Layout.WindowHeight = e.NewSize.Height;

        // R3.1: Esc in a tool window hands the keyboard back to the centre.
        AddHandler(ToolWindowFrame.EscapePressedEvent, OnToolWindowEscapePressed);

        // Move the keyboard into a popup's query box the moment it opens.
        ViewModel.QuickOpenViewModel.PropertyChanged += OnQuickOpenViewModelPropertyChanged;
        ViewModel.CommandPaletteViewModel.PropertyChanged += OnCommandPaletteViewModelPropertyChanged;
        ViewModel.SymbolQuickPickViewModel.PropertyChanged += OnSymbolQuickPickViewModelPropertyChanged;

        AttachedToVisualTree += OnAttachedToVisualTree;

        // T21: Ctrl+Tab switches centre tabs. Tunnel, because the editor, trees and tab strip all
        // take Tab themselves; releasing Ctrl commits.
        AddHandler(KeyDownEvent, OnShellKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnShellKeyUp, RoutingStrategies.Tunnel);
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || !e.KeyModifiers.HasFlag(KeyModifiers.Control))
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

    private void OnShellKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl && ViewModel.Documents.IsSwitcherOpen)
        {
            ViewModel.Documents.CommitSwitcher();
            CentreHost.FocusSelectedTab();
        }
    }

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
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
    private void OnSplitterDragCompleted(object? sender, global::Avalonia.Input.VectorEventArgs e)
    {
        var layout = ViewModel.Layout;
        if (sender == LeftSplitter)
        {
            layout.LeftWidth = WorkbenchGrid.ColumnDefinitions[LeftColumn].ActualWidth;
        }
        else if (sender == RightSplitter)
        {
            layout.RightWidth = WorkbenchGrid.ColumnDefinitions[RightColumn].ActualWidth;
        }
        else if (sender == BottomSplitter)
        {
            layout.BottomHeight = CentreGrid.RowDefinitions[BottomRow].ActualHeight;
        }

        ApplyLayoutSizes();
    }

    private void OnToolWindowEscapePressed(object? sender, RoutedEventArgs e) => CentreHost.FocusSelectedTab();

    // R5.8 (T16): every shell-wide gesture comes from ShellShortcuts, on the Window's own
    // KeyBindings - the only place a gesture works whatever has focus. Window KeyBindings see a key
    // after the focused control, so a box that handles Ctrl+Enter itself wins.
    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        foreach (var shortcut in ShellShortcuts.All)
        {
            if (CommandFor(shortcut.CommandId) is { } command)
            {
                window.KeyBindings.Add(new KeyBinding
                {
                    Gesture = new KeyGesture(Enum.Parse<Key>(shortcut.Key), ToKeyModifiers(shortcut.Modifiers)),
                    Command = command,
                });
            }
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

    private static KeyModifiers ToKeyModifiers(ShellModifiers modifiers) =>
        (modifiers.HasFlag(ShellModifiers.Control) ? KeyModifiers.Control : KeyModifiers.None)
        | (modifiers.HasFlag(ShellModifiers.Shift) ? KeyModifiers.Shift : KeyModifiers.None)
        | (modifiers.HasFlag(ShellModifiers.Alt) ? KeyModifiers.Alt : KeyModifiers.None);

    private void OnQuickOpenViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuickOpenViewModel.IsOpen) && ViewModel.QuickOpenViewModel.IsOpen)
        {
            Dispatcher.UIThread.Post(() => QuickOpenQueryBox.Focus());
        }
    }

    private void OnCommandPaletteViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen) && ViewModel.CommandPaletteViewModel.IsOpen)
        {
            Dispatcher.UIThread.Post(() => CommandPaletteQueryBox.Focus());
        }
    }

    private void OnSymbolQuickPickViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SymbolQuickPickViewModel.IsOpen) && ViewModel.SymbolQuickPickViewModel.IsOpen)
        {
            Dispatcher.UIThread.Post(() => SymbolQuickPickQueryBox.Focus());
        }
    }

    // Up/Down move the ListBox's own selection (SelectedResult is two-way bound to it).
    private void OnQuickOpenQueryBoxKeyDown(object? sender, KeyEventArgs e) =>
        HandlePopupKey(e, QuickOpenResultsList, ViewModel.QuickOpenViewModel.CloseCommand, ViewModel.QuickOpenViewModel.ActivateSelectedCommand);

    private void OnQuickOpenResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.QuickOpenViewModel.ActivateSelectedCommand.Execute(null);

    private void OnCommandPaletteQueryBoxKeyDown(object? sender, KeyEventArgs e) =>
        HandlePopupKey(e, CommandPaletteResultsList, ViewModel.CommandPaletteViewModel.CloseCommand, ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand);

    private void OnCommandPaletteResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand.Execute(null);

    private void OnSymbolQuickPickQueryBoxKeyDown(object? sender, KeyEventArgs e) =>
        HandlePopupKey(e, SymbolQuickPickResultsList, ViewModel.SymbolQuickPickViewModel.CloseCommand, ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand);

    private void OnSymbolQuickPickResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand.Execute(null);

    private static void HandlePopupKey(KeyEventArgs e, ListBox results, ICommand close, ICommand activate)
    {
        switch (e.Key)
        {
            case Key.Escape:
                close.Execute(null);
                break;
            case Key.Enter:
                activate.Execute(null);
                break;
            case Key.Down:
                MoveListBoxSelection(results, 1);
                break;
            case Key.Up:
                MoveListBoxSelection(results, -1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static void MoveListBoxSelection(ListBox listBox, int delta)
    {
        var count = listBox.ItemCount;
        if (count == 0)
        {
            return;
        }

        var currentIndex = listBox.SelectedIndex < 0 ? -1 : listBox.SelectedIndex;
        listBox.SelectedIndex = ((currentIndex + delta) % count + count) % count;
    }
}
