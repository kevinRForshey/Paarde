using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

using Avalonia.Controls.Primitives;
using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Icons;
using Paarde.Presentation.Models;
using Paarde.Avalonia.Services;
using Paarde.Avalonia.ViewModels;

using FluentAvalonia.UI.Controls;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

public partial class ShellView : UserControl
{
    // Keys WorkbenchDockViewModel.ActiveTabKey persists/compares
    // against, in the same order the TabItems appear in ShellView.axaml - the fallback design.md
    // flagged in case TabControl.SelectedItem can't bind directly against a string Header.
    private static readonly string[] TabKeysByIndex = ["Build", "Run", "Problems", "Terminal"];

    private readonly ObservableCollection<ProblemRow> _problemRows = [];

    public ShellViewModel ViewModel
    {
        get;
    }

    public ShellView()
    {
        ViewModel = App.GetService<ShellViewModel>();
        DataContext = ViewModel;
        InitializeComponent();

        ViewModel.NavigationService.Frame = NavigationFrame;
        ViewModel.NavigationViewService.Initialize(NavigationViewControl);

        // OutputTerminal stays ignorant of IPtyProcessManager (same
        // shape as Editor.GhostTextRequested above in ExplorerView.axaml.cs) - RunPanelViewModel
        // exposes thin passthroughs rather than this code-behind reaching past it to the service.
        OutputTerminal.InputReceived += ViewModel.RunPanelViewModel.WriteInput;
        OutputTerminal.Resized += ViewModel.RunPanelViewModel.Resize;

        // Follow-up fix (reported as "typing into the app running in the terminal did nothing"):
        // nothing moved keyboard focus into OutputTerminal, so keystrokes kept going wherever
        // focus already was (the Run button, which ignores letter keys) unless the user happened
        // to click into the output strip first. A real terminal grabs focus the moment something
        // interactive starts running in it - same PropertyChanged-reacts-in-code-behind pattern
        // TerminalView.axaml.cs already uses for its own View-only concern (caret-follows-output).
        ViewModel.RunPanelViewModel.PropertyChanged += OnRunPanelViewModelPropertyChanged;

        // Same InputReceived/Resized passthrough shape as
        // OutputTerminal above, reaching the shared WorkbenchDockViewModel.TerminalViewModel
        // instance instead of RunPanelViewModel's.
        DockTerminal.InputReceived += ViewModel.WorkbenchDockViewModel.TerminalViewModel.WriteInput;
        DockTerminal.Resized += ViewModel.WorkbenchDockViewModel.TerminalViewModel.Resize;

        // DockTabControl.SelectedIndex <-> ActiveTabKey, kept
        // in sync both ways in code-behind rather than a direct XAML binding - TabControl's
        // SelectedItem binds against the selected TabItem instance, not its Header, so a plain
        // string<->SelectedItem binding wouldn't resolve to anything.
        DockTabControl.SelectedIndex = Math.Max(Array.IndexOf(TabKeysByIndex, ViewModel.WorkbenchDockViewModel.ActiveTabKey), 0);
        ViewModel.WorkbenchDockViewModel.PropertyChanged += OnWorkbenchDockViewModelPropertyChanged;
        DockTabControl.SelectionChanged += OnDockTabControlSelectionChanged;

        // ProblemsList is populated/kept in sync here rather than
        // bound directly in XAML, since DiagnosticsAggregator.Diagnostics is a per-file dictionary
        // and the list needs a flat, display-ready row per diagnostic (design.md: "a pure
        // presentation flattening... not a new ViewModel-level collection type").
        ProblemsList.ItemsSource = _problemRows;
        RefreshProblemRows();
        ViewModel.WorkbenchDockViewModel.DiagnosticsAggregator.Changed += OnDiagnosticsAggregatorChanged;

        // Move keyboard focus into the popup's own query box the moment
        // it opens - neither popup has anything else to give it, and without this the global
        // Ctrl+P/Ctrl+Shift+P KeyBinding would leave focus wherever it already was.
        ViewModel.QuickOpenViewModel.PropertyChanged += OnQuickOpenViewModelPropertyChanged;
        ViewModel.CommandPaletteViewModel.PropertyChanged += OnCommandPaletteViewModelPropertyChanged;
        ViewModel.SymbolQuickPickViewModel.PropertyChanged += OnSymbolQuickPickViewModelPropertyChanged;

        AttachedToVisualTree += OnAttachedToVisualTree;
        NavigationViewControl.TemplateApplied += OnNavigationViewTemplateApplied;

        InsertFlowWizardMenuItemsIfNeededAsync();
    }

    // FlowWizard mode: the step rail is the one way to move between flow steps, so the nav pane
    // doesn't list them again under different names (ToDo, Compose, Review, Test, Git). It shows a
    // single "Guided flow" entry that returns to whichever flow page you were last on, plus the
    // tools pages (Explorer, Terminal, History, Settings). Inserted here (rather than in XAML)
    // since the mode is a runtime setting. Fire-and-forget async, same shape as the other
    // constructor-kickoff reads in this codebase.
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

        _flowNavItem = new NavigationViewItem { Content = "Guided flow", IconSource = NavIconSources.Create(NavIcons.Home) };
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
        NavigationHelper.SetNavigateTo(_flowNavItem, _lastFlowPageKey ?? FlowCoordinator.PageKeyFor(step == Core.Flow.FlowStep.Done ? Core.Flow.FlowStep.Git : step));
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

    // specs/spec-working-set R2.1: the Settings item is built by NavigationView's template, so its
    // icon is replaced once the template has been applied.
    private void OnNavigationViewTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (NavigationViewControl.SettingsItem is NavigationViewItem settingsItem)
        {
            settingsItem.IconSource = NavIconSources.Create(NavIcons.Settings);
        }
    }

    // Ctrl+P/Ctrl+Shift+P must work regardless of which control has focus - the
    // only place that's true app-wide is the Window's own KeyBindings (TopLevel.KeyBindings);
    // ShellView itself is a UserControl, which has no such collection. App.axaml.cs's F12
    // DevTools gesture is the one existing precedent for attaching a KeyGesture this way.
    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }

        // MainWindow extends its content into the title bar, where Windows still draws its own
        // minimize/maximize/close buttons (three 46-px buttons) over the top-right corner - so the
        // toolbar stops short of them rather than putting Stop underneath.
        if (OperatingSystem.IsWindows() && window.ExtendClientAreaToDecorationsHint)
        {
            ToolbarGrid.Margin = new Thickness(ToolbarGrid.Margin.Left, ToolbarGrid.Margin.Top, ToolbarGrid.Margin.Right + 138, ToolbarGrid.Margin.Bottom);
        }

        window.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.P, KeyModifiers.Control),
            Command = ViewModel.QuickOpenViewModel.OpenCommand,
        });

        window.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.P, KeyModifiers.Control | KeyModifiers.Shift),
            Command = ViewModel.CommandPaletteViewModel.OpenCommand,
        });

        // Ctrl+Shift+O, the same keybind VS Code itself uses for Go
        // to Symbol in File.
        window.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.O, KeyModifiers.Control | KeyModifiers.Shift),
            Command = ViewModel.SymbolQuickPickViewModel.OpenCommand,
        });

        // Epic 35 R2.4: Flow: Next Step / Previous Step. Next only fires a primary that just
        // navigates (FlowFooterViewModel.NextStep), never one that applies, commits or pushes.
        window.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Right, KeyModifiers.Control | KeyModifiers.Alt),
            Command = ViewModel.FlowFooter.NextStepCommand,
        });

        window.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Left, KeyModifiers.Control | KeyModifiers.Alt),
            Command = ViewModel.FlowFooter.PreviousStepCommand,
        });
    }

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

    // Up/Down move QuickOpenResultsList's own selection (which SelectedResult is two-way
    // bound to) rather than touching the view model directly - same "code-behind moves the
    // ListBox, not the VM property" shape PromptView.axaml.cs's MoveMentionSelection already uses.
    private void OnQuickOpenQueryBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                ViewModel.QuickOpenViewModel.CloseCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Enter:
                ViewModel.QuickOpenViewModel.ActivateSelectedCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Down:
                MoveListBoxSelection(QuickOpenResultsList, 1);
                e.Handled = true;
                break;

            case Key.Up:
                MoveListBoxSelection(QuickOpenResultsList, -1);
                e.Handled = true;
                break;
        }
    }

    private void OnQuickOpenResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.QuickOpenViewModel.ActivateSelectedCommand.Execute(null);

    private void OnCommandPaletteQueryBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                ViewModel.CommandPaletteViewModel.CloseCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Enter:
                ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Down:
                MoveListBoxSelection(CommandPaletteResultsList, 1);
                e.Handled = true;
                break;

            case Key.Up:
                MoveListBoxSelection(CommandPaletteResultsList, -1);
                e.Handled = true;
                break;
        }
    }

    private void OnCommandPaletteResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.CommandPaletteViewModel.ExecuteSelectedCommand.Execute(null);

    private void OnSymbolQuickPickQueryBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                ViewModel.SymbolQuickPickViewModel.CloseCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Enter:
                ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.Down:
                MoveListBoxSelection(SymbolQuickPickResultsList, 1);
                e.Handled = true;
                break;

            case Key.Up:
                MoveListBoxSelection(SymbolQuickPickResultsList, -1);
                e.Handled = true;
                break;
        }
    }

    private void OnSymbolQuickPickResultDoubleTapped(object? sender, TappedEventArgs e) =>
        ViewModel.SymbolQuickPickViewModel.ActivateSelectedCommand.Execute(null);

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

    private void OnRunPanelViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsRunning) && ViewModel.RunPanelViewModel.IsRunning)
        {
            // Bug found via a headless harness reproducing this exact PropertyChanged sequence
            // (reported as "the app clearly runs and shows output, but it won't take any
            // input"): Porta.Pty's Linux StartTerminalAsync is fully synchronous (forkpty via a
            // native call, wrapped in Task.FromResult), so `await _ptyProcessManager.StartAsync`
            // in RunPanelViewModel.RunAsync never actually yields - WorkbenchDockViewModel's
            // IsExpanded = true and IsRunning = true both fire within the same synchronous call
            // stack as the Run button click, before Avalonia's layout pass ever expands the
            // (collapsed-by-default) Expander. Calling Focus() here directly targets a still-0x0
            // OutputTerminal and silently fails - confirmed via the harness: Focus() returns
            // false and IsFocused stays false, even though the Expander visibly finishes
            // expanding moments later. Deferring to DispatcherPriority.Loaded - confirmed via the
            // same harness to run after the pending layout/render pass - lets the Expander's
            // layout settle first, so OutputTerminal has real bounds by the time Focus() actually
            // runs.
            Dispatcher.UIThread.Post(() => OutputTerminal.Focus(), DispatcherPriority.Loaded);
        }
    }

    private void OnWorkbenchDockViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkbenchDockViewModel.ActiveTabKey))
        {
            return;
        }

        var index = Math.Max(Array.IndexOf(TabKeysByIndex, ViewModel.WorkbenchDockViewModel.ActiveTabKey), 0);
        if (DockTabControl.SelectedIndex != index)
        {
            DockTabControl.SelectedIndex = index;
        }

        FocusDockTerminalIfActive();
    }

    private void OnDockTabControlSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var index = DockTabControl.SelectedIndex;
        if (index >= 0 && index < TabKeysByIndex.Length)
        {
            ViewModel.WorkbenchDockViewModel.ActiveTabKey = TabKeysByIndex[index];
        }

        FocusDockTerminalIfActive();
    }

    // Bug reported as "the console built into the IDE doesn't show my input": unlike OutputTerminal
    // above (focused via OnRunPanelViewModelPropertyChanged whenever a run starts), nothing ever
    // moved keyboard focus into DockTerminal - clicking the Terminal tab just changed which
    // TabItem's content was visible, so keystrokes kept going wherever focus already was. Called
    // from both directions ActiveTabKey can change (user clicking the tab, or code setting
    // ActiveTabKey directly) so the dock terminal always ends up focused once it's the visible tab.
    private void FocusDockTerminalIfActive()
    {
        if (ViewModel.WorkbenchDockViewModel.ActiveTabKey == "Terminal")
        {
            DockTerminal.Focus();
        }
    }

    // Enter in the dock's command box runs the command, same as TerminalView's own command box.
    private void OnDockCommandTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        var terminalViewModel = ViewModel.WorkbenchDockViewModel.TerminalViewModel;
        if (e.Key == Key.Enter && terminalViewModel.RunCommandCommand.CanExecute(null))
        {
            terminalViewModel.RunCommandCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnDiagnosticsAggregatorChanged() => Dispatcher.UIThread.Post(RefreshProblemRows);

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
}
