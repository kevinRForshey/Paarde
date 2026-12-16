using System.Collections.ObjectModel;
using System.ComponentModel;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

using VirtualKey = Windows.System.VirtualKey;

namespace Paarde.WinUI.Views.Workbench;

public sealed partial class BottomPanel : UserControl
{
    // What a terminal does on "clear": erase the screen and home the cursor.
    private static readonly byte[] ClearScreenSequence = "\u001b[2J\u001b[H"u8.ToArray();

    private readonly ObservableCollection<ProblemRow> _problemRows = [];

    public BottomPanel()
    {
        Dock = App.GetService<WorkbenchDockViewModel>();
        Layout = App.GetService<WorkbenchLayoutViewModel>();
        InitializeComponent();

        // The frame's hide button follows whichever bottom window is open.
        Frame.HideCommand = Layout.Bottom?.ToggleCommand;
        ProblemsList.ItemsSource = _problemRows;

        // The terminals stay ignorant of the PTY services; the view models pass input and size on.
        OutputTerminal.InputReceived += Dock.RunPanelViewModel.WriteInput;
        OutputTerminal.Resized += Dock.RunPanelViewModel.Resize;
        DockTerminal.InputReceived += Dock.TerminalViewModel.WriteInput;
        DockTerminal.Resized += Dock.TerminalViewModel.Resize;

        // A program that starts running takes the keyboard, as in a real terminal.
        Dock.RunPanelViewModel.PropertyChanged += OnRunPanelPropertyChanged;

        // Problems: a flat row per diagnostic, rebuilt when the aggregator changes (off the UI thread).
        RefreshProblemRows();
        Dock.DiagnosticsAggregator.Changed += () => DispatcherQueue.TryEnqueue(RefreshProblemRows);

        Layout.PropertyChanged += OnLayoutPropertyChanged;
        ShowOpenTab();
    }

    public WorkbenchDockViewModel Dock
    {
        get;
    }

    public WorkbenchLayoutViewModel Layout
    {
        get;
    }

    // R3.1: the shell moves the keyboard back to the centre.
    public event EventHandler? EscapePressed
    {
        add => Frame.EscapePressed += value;
        remove => Frame.EscapePressed -= value;
    }

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkbenchLayoutViewModel.Bottom) or nameof(WorkbenchLayoutViewModel.LastBottomId))
        {
            Frame.HideCommand = Layout.Bottom?.ToggleCommand;
            ShowOpenTab();
        }
    }

    // R4.2: one of the four contents shows at a time.
    private void ShowOpenTab()
    {
        var id = Layout.Bottom?.Id ?? Layout.LastBottomId;
        BuildTerminal.Visibility = Visible(id == ToolWindowCatalog.Build);
        OutputTerminal.Visibility = Visible(id == ToolWindowCatalog.Run);
        ProblemsList.Visibility = Visible(id == ToolWindowCatalog.Problems);
        TerminalPane.Visibility = Visible(id == ToolWindowCatalog.Terminal);
        if (id == ToolWindowCatalog.Terminal && Layout.IsBottomOpen)
        {
            // Low priority: the panel may only be opening in this same call, and focus on an element
            // that hasn't been laid out yet does nothing.
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => DockTerminal.Focus(FocusState.Programmatic));
        }
    }

    private static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TabsList.SelectedItem is ToolWindowViewModel { IsOpen: false } window)
        {
            Layout.Open(window.Id);
        }
    }

    private void OnRunPanelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsRunning) && Dock.RunPanelViewModel.IsRunning)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => OutputTerminal.Focus(FocusState.Programmatic));
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        switch (Layout.Bottom?.Id)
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
    private void OnDockCommandTextBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var terminal = Dock.TerminalViewModel;
        if (e.Key == VirtualKey.Enter && terminal.RunCommandCommand.CanExecute(null))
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
