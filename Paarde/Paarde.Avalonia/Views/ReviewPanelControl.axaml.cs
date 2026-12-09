using Avalonia;
using Avalonia.Controls;

using Microsoft.Extensions.Logging;

using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;

namespace Paarde.Avalonia.Views;

public partial class ReviewPanelControl : UserControl
{
    // Unlike TutorialView (a navigated page that resolved its own TutorialViewModel
    // from DI), this control's DataContext is supplied externally - AssistantPanelControl binds it
    // to AssistantPanel.Review - so there's no ViewModel property/DataContext assignment here; every
    // binding in the XAML resolves against whatever DataContext is handed to this control.
    // Where UiTask.Run reports async work that failed unexpectedly.
    private readonly ILogger _logger = App.GetService<ILogger<ReviewPanelControl>>();

    private readonly ResizablePaneHelper _paneHelper;

    // The guided flow's Review page hides this control's own Apply button: the flow footer's
    // "Apply selected changes" is the one primary action there. The Assistant panel keeps it.
    public static readonly StyledProperty<bool> ShowApplyButtonProperty =
        AvaloniaProperty.Register<ReviewPanelControl, bool>(nameof(ShowApplyButton), defaultValue: true);

    public bool ShowApplyButton
    {
        get => GetValue(ShowApplyButtonProperty);
        set => SetValue(ShowApplyButtonProperty, value);
    }

    public ReviewPanelControl()
    {
        InitializeComponent();

        _paneHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[0], App.GetService<ILocalSettingsService>(), WorkspaceLayoutSettingsKeys.ReviewFileListWidth, defaultWidth: 280);
        Loaded += (_, _) => UiTask.Run(_logger, () => _paneHelper.RestoreAsync(), "ReviewPanelControl.Loaded");
        FileListSplitter.DragCompleted += (_, _) => _paneHelper.OnSplitterDragCompleted();
    }
}
