using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;

using VirtualKey = Windows.System.VirtualKey;

using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.WinUI.Helpers;
using Paarde.WinUI.ViewModels;

namespace Paarde.WinUI.Views;

public sealed partial class ShellView : UserControl
{
    // PalettePopupBorderStyle's Width in ShellView.xaml.
    private const double PalettePopupWidth = 480;

    private readonly ObservableCollection<ProblemRow> _problemRows = [];

    public ShellViewModel ViewModel
    {
        get;
    }

    public ShellView()
    {
        ViewModel = App.GetService<ShellViewModel>();
        InitializeComponent();

        ViewModel.NavigationService.Frame = NavigationFrame;
        ViewModel.NavigationViewService.Initialize(NavigationViewControl);

        // specs/terminal-emulation T6 / ide-workbench-shell R1.3: the dock's terminals stay
        // ignorant of IPtyProcessManager; the view models expose thin passthroughs.
        OutputTerminal.InputReceived += ViewModel.RunPanelViewModel.WriteInput;
        OutputTerminal.Resized += ViewModel.RunPanelViewModel.Resize;
        DockTerminal.InputReceived += ViewModel.WorkbenchDockViewModel.TerminalViewModel.WriteInput;
        DockTerminal.Resized += ViewModel.WorkbenchDockViewModel.TerminalViewModel.Resize;

        // A run grabs keyboard focus for its output terminal, the way a real terminal does.
        ViewModel.RunPanelViewModel.PropertyChanged += OnRunPanelViewModelPropertyChanged;

        // Selector bar <-> ActiveTabKey, both ways.
        ShowDockTab(ViewModel.WorkbenchDockViewModel.ActiveTabKey);
        ViewModel.WorkbenchDockViewModel.PropertyChanged += OnWorkbenchDockViewModelPropertyChanged;

        // DiagnosticsAggregator.Diagnostics is a per-file dictionary; the Problems list needs
        // one flat row per diagnostic.
        ProblemsList.ItemsSource = _problemRows;
        RefreshProblemRows();
        ViewModel.WorkbenchDockViewModel.DiagnosticsAggregator.Changed += OnDiagnosticsAggregatorChanged;

        // Centre each popup and move keyboard focus into its query box the
        // moment it opens - nothing else in the popup would take it.
        ViewModel.QuickOpenViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.QuickOpenViewModel.IsOpen, QuickOpenPopup, QuickOpenQueryBox);
        ViewModel.CommandPaletteViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.CommandPaletteViewModel.IsOpen, CommandPalettePopup, CommandPaletteQueryBox);
        ViewModel.SymbolQuickPickViewModel.PropertyChanged += (_, e) =>
            OnPalettePopupPropertyChanged(e, ViewModel.SymbolQuickPickViewModel.IsOpen, SymbolQuickPickPopup, SymbolQuickPickQueryBox);

        NavigationViewControl.Loaded += OnNavigationViewLoaded;
        InsertFlowWizardMenuItemsIfNeededAsync();
        ViewModel.FlowFooter.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModel.FlowFooter.PrimaryPulse) && ViewModel.FlowFooter.PrimaryPulse)
            {
                PulseFlowPrimary();
            }
        };
    }

    // NavigationView.SelectedItem is the raw NavigationViewItem; the header shows that item's label.
    // Instance (not static) because x:Bind's generated code calls it through the page instance.
    public object? GetHeader(object? selected) => (selected as NavigationViewItem)?.Content;

    // Avalonia's binding used StringFormat='{}{0} dirty', which x:Bind doesn't have.
    public string FormatDirtyCount(int count) => $"{count} dirty";

    private void OnQuickOpenAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.QuickOpenViewModel.OpenCommand.Execute(null);
        args.Handled = true;
    }

    private void OnCommandPaletteAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.CommandPaletteViewModel.OpenCommand.Execute(null);
        args.Handled = true;
    }

    private void OnSymbolQuickPickAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.SymbolQuickPickViewModel.OpenCommand.Execute(null);
        args.Handled = true;
    }

    private void OnPalettePopupPropertyChanged(PropertyChangedEventArgs e, bool isOpen, Popup popup, TextBox queryBox)
    {
        if (e.PropertyName != nameof(QuickOpenViewModel.IsOpen) || !isOpen)
        {
            return;
        }

        // The popup's origin is row 1's top-left; its Border has a fixed width.
        popup.HorizontalOffset = Math.Max(0, (ActualWidth - PalettePopupWidth) / 2);
        popup.VerticalOffset = 8;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => queryBox.Focus(FocusState.Programmatic));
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

    private void OnRunPanelViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsRunning) && ViewModel.RunPanelViewModel.IsRunning)
        {
            // Low priority so the dock's expand/tab switch (raised in the same call stack) has been
            // laid out before focus moves - Avalonia defers to DispatcherPriority.Loaded for the
            // same reason.
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => OutputTerminal.Focus(FocusState.Programmatic));
        }
    }

    private void OnWorkbenchDockViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkbenchDockViewModel.ActiveTabKey))
        {
            ShowDockTab(ViewModel.WorkbenchDockViewModel.ActiveTabKey);
        }
    }

    private void OnDockSelectorBarSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem?.Tag is string key)
        {
            ViewModel.WorkbenchDockViewModel.ActiveTabKey = key;
            ShowDockTab(key);
        }
    }

    private void ShowDockTab(string key)
    {
        var item = DockSelectorBar.Items.FirstOrDefault(i => (string)i.Tag == key) ?? DockSelectorBar.Items[1];
        if (!ReferenceEquals(DockSelectorBar.SelectedItem, item))
        {
            DockSelectorBar.SelectedItem = item;
        }

        var activeKey = (string)item.Tag;
        BuildTerminal.Visibility = activeKey == "Build" ? Visibility.Visible : Visibility.Collapsed;
        OutputTerminal.Visibility = activeKey == "Run" ? Visibility.Visible : Visibility.Collapsed;
        ProblemsList.Visibility = activeKey == "Problems" ? Visibility.Visible : Visibility.Collapsed;
        DockTerminalPane.Visibility = activeKey == "Terminal" ? Visibility.Visible : Visibility.Collapsed;

        // Clicking the Terminal tab should let the user type straight into it.
        if (activeKey == "Terminal")
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => DockTerminal.Focus(FocusState.Programmatic));
        }
    }

    // Enter in the dock's command box runs the command, same as TerminalView's own command box.
    private void OnDockCommandTextBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var terminalViewModel = ViewModel.WorkbenchDockViewModel.TerminalViewModel;
        if (e.Key == VirtualKey.Enter && terminalViewModel.RunCommandCommand.CanExecute(null))
        {
            terminalViewModel.RunCommandCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Changed fires off the UI thread.
    private void OnDiagnosticsAggregatorChanged() => DispatcherQueue.TryEnqueue(RefreshProblemRows);

    private void RefreshProblemRows()
    {
        _problemRows.Clear();

        foreach (var (filePath, diagnostics) in ViewModel.WorkbenchDockViewModel.DiagnosticsAggregator.Diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                _problemRows.Add(new ProblemRow(filePath, diagnostic.Start, diagnostic.Severity, diagnostic.Message));
            }
        }
    }

    // FlowWizard mode (Epic 35, same as Paarde.Avalonia): the step rail is the one way to move
    // between flow steps, so the nav pane doesn't list them again under different names (ToDo,
    // Test, Git). It shows a single "Guided flow" entry that returns to whichever flow page you
    // were last on, plus the tools pages (Explorer, Terminal, History, Settings). Inserted here
    // (rather than in XAML) since the mode is a runtime setting.
    private async void InsertFlowWizardMenuItemsIfNeededAsync()
    {
        var localSettingsService = App.GetService<ILocalSettingsService>();
        var interfaceMode = await localSettingsService.ReadSettingAsync<InterfaceMode?>(InterfaceModeSettingsKeys.Mode) ?? InterfaceMode.EditorFocused;
        if (interfaceMode != InterfaceMode.FlowWizard)
        {
            return;
        }

        var menuItems = NavigationViewControl.MenuItems;
        foreach (var stepPage in new[] { typeof(SpecTodoViewModel), typeof(TestViewModel), typeof(GitViewModel) })
        {
            var index = IndexOfNavItem(menuItems, stepPage.FullName);
            if (index >= 0)
            {
                menuItems.RemoveAt(index);
            }
        }

        _flowNavItem = new NavigationViewItem { Content = "Guided flow", Icon = NavIconFactory.Create(NavIcons.Home) };
        UpdateFlowNavTarget();
        menuItems.Insert(0, _flowNavItem);
        ViewModel.FlowCoordinator.PropertyChanged += (_, _) => UpdateFlowNavTarget();
        ViewModel.FlowCoordinator.StateChanged += (_, _) => UpdateFlowNavTarget();

        // Highlight it right away if a flow page is already showing.
        if (ViewModel.FlowCoordinator.ActivePage != null)
        {
            ViewModel.Selected = _flowNavItem;
        }
    }

    private NavigationViewItem? _flowNavItem;
    private string? _lastFlowPageKey;

    // Points the "Guided flow" nav entry at the flow page last shown (e.g. Review, mid-Implement),
    // or the current step's page before any flow page has been visited. Runs before the shell picks
    // the selected nav item for a navigation, so the entry stays highlighted on every flow page.
    private void UpdateFlowNavTarget()
    {
        if (_flowNavItem is null)
        {
            return;
        }

        if (ViewModel.FlowCoordinator.ActivePage != null && ViewModel.NavigationService.Frame?.GetPageViewModel() is { } pageViewModel)
        {
            _lastFlowPageKey = pageViewModel.GetType().FullName;
        }

        var step = ViewModel.FlowCoordinator.CurrentStep;
        NavigationHelper.SetNavigateTo(_flowNavItem, _lastFlowPageKey ?? FlowCoordinator.PageKeyFor(step == FlowStep.Done ? FlowStep.Git : step));
    }

    private void OnNextFlowStepAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.FlowFooter.NextStepCommand.Execute(null);
        args.Handled = true;
    }

    private void OnPreviousFlowStepAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        ViewModel.FlowFooter.PreviousStepCommand.Execute(null);
        args.Handled = true;
    }

    private static int IndexOfNavItem(IList<object> menuItems, string? navigateTo)
    {
        for (var i = 0; i < menuItems.Count; i++)
        {
            if (menuItems[i] is NavigationViewItem item && NavigationHelper.GetNavigateTo(item) == navigateTo)
            {
                return i;
            }
        }

        return -1;
    }

    // specs/spec-working-set R2.1: NavigationView builds the Settings item from its template, so
    // its icon is replaced once the control has loaded.
    private void OnNavigationViewLoaded(object sender, RoutedEventArgs e)
    {
        if (NavigationViewControl.SettingsItem is NavigationViewItem settingsItem)
        {
            settingsItem.Icon = NavIconFactory.Create(NavIcons.Settings);
        }
    }

    // No auto-advance: when a step's work is done its big button turns into "Continue →" and grows
    // and shrinks a few times to draw the eye (Avalonia: the Button.flow-primary.pulse style).
    private void PulseFlowPrimary()
    {
        var storyboard = new Storyboard { RepeatBehavior = new RepeatBehavior(4), AutoReverse = true };
        foreach (var property in new[] { "ScaleX", "ScaleY" })
        {
            var animation = new DoubleAnimation
            {
                To = 1.06,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Storyboard.SetTarget(animation, FlowPrimaryScale);
            Storyboard.SetTargetProperty(animation, property);
            storyboard.Children.Add(animation);
        }

        storyboard.Begin();
    }
}
