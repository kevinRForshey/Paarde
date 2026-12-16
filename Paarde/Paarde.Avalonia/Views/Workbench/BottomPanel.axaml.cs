using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Paarde.Avalonia.ViewModels;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views.Workbench;

public partial class BottomPanel : UserControl
{
    // What a terminal does on "clear": erase the screen and home the cursor.
    private static readonly byte[] ClearScreenSequence = "\u001b[2J\u001b[H"u8.ToArray();

    private readonly ObservableCollection<ProblemRow> _problemRows = [];
    private ShellViewModel? _shell;

    public BottomPanel()
    {
        InitializeComponent();
        ProblemsList.ItemsSource = _problemRows;
    }

    private WorkbenchDockViewModel Dock => _shell!.WorkbenchDockViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_shell is not null || DataContext is not ShellViewModel shell)
        {
            return;
        }

        _shell = shell;

        // The terminals stay ignorant of the PTY services; the view models pass input and size on.
        OutputTerminal.InputReceived += Dock.RunPanelViewModel.WriteInput;
        OutputTerminal.Resized += Dock.RunPanelViewModel.Resize;
        DockTerminal.InputReceived += Dock.TerminalViewModel.WriteInput;
        DockTerminal.Resized += Dock.TerminalViewModel.Resize;

        // A program that starts running takes the keyboard, as in a real terminal. Posted at
        // Loaded priority: the panel may only be opening in this same call (see the old ShellView
        // note), and Focus() on a control with no bounds yet does nothing.
        Dock.RunPanelViewModel.PropertyChanged += OnRunPanelPropertyChanged;

        // Problems: a flat row per diagnostic, rebuilt when the aggregator changes.
        RefreshProblemRows();
        Dock.DiagnosticsAggregator.Changed += () => Dispatcher.UIThread.Post(RefreshProblemRows);

        shell.Layout.PropertyChanged += OnLayoutPropertyChanged;
        ShowOpenTab();
    }

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkbenchLayoutViewModel.Bottom) or nameof(WorkbenchLayoutViewModel.LastBottomId))
        {
            ShowOpenTab();
        }
    }

    // R4.2: one of the four contents shows at a time; all four stay alive so output and the
    // terminal's session survive switching tabs.
    private void ShowOpenTab()
    {
        var id = _shell!.Layout.Bottom?.Id ?? _shell.Layout.LastBottomId;
        BuildTerminal.IsVisible = id == ToolWindowCatalog.Build;
        OutputTerminal.IsVisible = id == ToolWindowCatalog.Run;
        ProblemsList.IsVisible = id == ToolWindowCatalog.Problems;
        TerminalPane.IsVisible = id == ToolWindowCatalog.Terminal;
        if (id == ToolWindowCatalog.Terminal && _shell.Layout.IsBottomOpen)
        {
            Dispatcher.UIThread.Post(() => DockTerminal.Focus(), DispatcherPriority.Loaded);
        }
    }

    private void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (TabsList.SelectedItem is ToolWindowViewModel window && !window.IsOpen)
        {
            _shell?.Layout.Open(window.Id);
        }
    }

    private void OnRunPanelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsRunning) && Dock.RunPanelViewModel.IsRunning)
        {
            Dispatcher.UIThread.Post(() => OutputTerminal.Focus(), DispatcherPriority.Loaded);
        }
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        switch (_shell?.Layout.Bottom?.Id)
        {
            case ToolWindowCatalog.Build:
                Dock.RunPanelViewModel.BuildOutputBuffer.Feed(ClearScreenSequence);
                break;
            case ToolWindowCatalog.Run:
                Dock.RunPanelViewModel.RunOutputBuffer.Feed(ClearScreenSequence);
                break;
            case ToolWindowCatalog.Terminal:
                Dock.TerminalViewModel.ClearOutputCommand.Execute(null);
                break;
        }
    }

    // Enter in the command box runs the command, as in the Terminal page.
    private void OnDockCommandTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        var terminal = Dock.TerminalViewModel;
        if (e.Key == Key.Enter && terminal.RunCommandCommand.CanExecute(null))
        {
            terminal.RunCommandCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void RefreshProblemRows()
    {
        _problemRows.Clear();
        foreach (var (filePath, diagnostics) in Dock.DiagnosticsAggregator.Diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                _problemRows.Add(new ProblemRow(filePath, diagnostic.Start, diagnostic.Severity, diagnostic.Message));
            }
        }
    }
}
