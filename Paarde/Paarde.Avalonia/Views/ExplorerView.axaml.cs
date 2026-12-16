using Avalonia.Controls;
using Avalonia.Interactivity;

using Microsoft.Extensions.Logging;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

// specs/passenger-style-shell T21: the file tree and the Agent panel. The files the tree opens are
// centre tabs (Workbench/FileDocumentView), and Ctrl+Tab is the shell's (ShellView).
public partial class ExplorerView : UserControl
{
    public ExplorerViewModel ViewModel
    {
        get;
    }

    // Where UiTask.Run reports async work that failed unexpectedly.
    private readonly ILogger _logger = App.GetService<ILogger<ExplorerView>>();

    private readonly ResizablePaneHelper _paneHelper;

    // Restored asynchronously on Loaded; null until then.
    private ResizablePaneHelper? _assistantPanelHelper;

    public ExplorerView()
    {
        ViewModel = App.GetService<ExplorerViewModel>();
        DataContext = ViewModel;
        InitializeComponent();

        _paneHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[0], App.GetService<ILocalSettingsService>(), WorkspaceLayoutSettingsKeys.ExplorerTreeWidth, defaultWidth: 220);
        Loaded += (_, _) => UiTask.Run(_logger, () => _paneHelper.RestoreAsync(), "ExplorerView.Loaded");
        TreeSplitter.DragCompleted += (_, _) => _paneHelper.OnSplitterDragCompleted();

        Loaded += (_, _) => UiTask.Run(_logger, () => InitializeAssistantPanelHelperAsync(), "ExplorerView.Loaded");
        AssistantPanelSplitter.DragCompleted += (_, _) => _assistantPanelHelper?.OnSplitterDragCompleted();
    }

    // Prompts are written in the flow's Build step now, so the Agent panel starts collapsed (the
    // Agent button reopens it at 280) for users with no saved width yet.
    private async Task InitializeAssistantPanelHelperAsync()
    {
        var localSettingsService = App.GetService<ILocalSettingsService>();
        _assistantPanelHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[4], localSettingsService, WorkspaceLayoutSettingsKeys.ExplorerAssistantPanelWidth, defaultWidth: 280, startsCollapsed: true);
        await _assistantPanelHelper.RestoreAsync();
    }

    private void OnToggleAssistantPanelButtonClick(object? sender, RoutedEventArgs e)
    {
        _assistantPanelHelper?.ToggleCollapse();
        _assistantPanelHelper?.OnSplitterDragCompleted();
    }
}
