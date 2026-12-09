using Avalonia.Controls;

using Microsoft.Extensions.Logging;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.Views;

public partial class HistoryView : UserControl
{
    public HistoryViewModel ViewModel
    {
        get;
    }

    // Where UiTask.Run reports async work that failed unexpectedly.
    private readonly ILogger _logger = App.GetService<ILogger<HistoryView>>();

    private readonly ResizablePaneHelper _sessionListPaneHelper;
    private readonly ResizablePaneHelper _fileListPaneHelper;

    public HistoryView()
    {
        ViewModel = App.GetService<HistoryViewModel>();
        DataContext = ViewModel;
        InitializeComponent();

        var localSettingsService = App.GetService<ILocalSettingsService>();
        _sessionListPaneHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[0], localSettingsService, WorkspaceLayoutSettingsKeys.HistorySessionListWidth, defaultWidth: 300);
        _fileListPaneHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[2], localSettingsService, WorkspaceLayoutSettingsKeys.HistoryFileListWidth, defaultWidth: 260);

        Loaded += (_, _) => UiTask.Run(_logger, async () =>
        {
            await _sessionListPaneHelper.RestoreAsync();
            await _fileListPaneHelper.RestoreAsync();
        }, "HistoryView.Loaded");
        SessionListSplitter.DragCompleted += (_, _) => _sessionListPaneHelper.OnSplitterDragCompleted();
        HistoryFileListSplitter.DragCompleted += (_, _) => _fileListPaneHelper.OnSplitterDragCompleted();
    }
}
