using Paarde.Core.Contracts.Services;
using Paarde.Presentation.ViewModels.Workbench;

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paarde.Presentation.ViewModels;

// A DI singleton (constructed as a ShellViewModel property, same
// pattern as RunPanelViewModel/StatusBarViewModel) so it backs ShellView's output dock across
// every page navigation instead of being created and torn down with one page.
public partial class WorkbenchDockViewModel : ObservableObject
{
    public RunPanelViewModel RunPanelViewModel { get; }

    // Promoted to a DI singleton (App.axaml.cs) so this is the
    // exact same instance TerminalView (the page) binds to - one live PTY session, not two.
    public TerminalViewModel TerminalViewModel { get; }

    public IDiagnosticsAggregator DiagnosticsAggregator { get; }

    // "Build" | "Run" | "Problems" | "Terminal". specs/passenger-style-shell R4.4: these forward to
    // WorkbenchLayoutViewModel's bottom side, which now owns the state and its persistence; they
    // stay so the WinUI shell (until T23) and the existing tabs keep binding to the same names.
    public string ActiveTabKey
    {
        get => WorkbenchLayoutViewModel.ToDockTabKey(Layout.Bottom?.Id ?? Layout.LastBottomId);
        set
        {
            if (WorkbenchLayoutViewModel.FromDockTabKey(value) is not { } id)
            {
                return;
            }

            if (Layout.IsBottomOpen)
            {
                Layout.Open(id);
            }
            else
            {
                Layout.LastBottomId = id;
            }
        }
    }

    public bool IsExpanded
    {
        get => Layout.IsBottomOpen;
        set
        {
            if (value)
            {
                Layout.ShowBottom();
            }
            else
            {
                Layout.Hide(Workbench.ToolWindowSide.Bottom);
            }
        }
    }

    public Workbench.WorkbenchLayoutViewModel Layout { get; }

    public WorkbenchDockViewModel(
        RunPanelViewModel runPanelViewModel,
        TerminalViewModel terminalViewModel,
        IDiagnosticsAggregator diagnosticsAggregator,
        Workbench.WorkbenchLayoutViewModel layout)
    {
        RunPanelViewModel = runPanelViewModel;
        TerminalViewModel = terminalViewModel;
        DiagnosticsAggregator = diagnosticsAggregator;
        Layout = layout;

        runPanelViewModel.PropertyChanged += OnRunPanelViewModelPropertyChanged;
        layout.PropertyChanged += OnLayoutPropertyChanged;
    }

    private void OnLayoutPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Workbench.WorkbenchLayoutViewModel.Bottom) or nameof(Workbench.WorkbenchLayoutViewModel.LastBottomId))
        {
            OnPropertyChanged(nameof(ActiveTabKey));
        }

        if (e.PropertyName == nameof(Workbench.WorkbenchLayoutViewModel.Bottom))
        {
            OnPropertyChanged(nameof(IsExpanded));
        }
    }

    // R5.2-equivalent: starting an action should bring you to it. specs/passenger-style-shell R4.3:
    // that now means opening the Build or Run window in the bottom panel.
    private void OnRunPanelViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsBuilding) && RunPanelViewModel.IsBuilding)
        {
            Layout.Open(Workbench.ToolWindowCatalog.Build);
        }
        else if (e.PropertyName == nameof(RunPanelViewModel.IsRunning) && RunPanelViewModel.IsRunning)
        {
            Layout.Open(Workbench.ToolWindowCatalog.Run);
        }
    }
}
