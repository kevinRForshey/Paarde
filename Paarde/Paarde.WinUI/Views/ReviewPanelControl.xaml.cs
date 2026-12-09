using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.WinUI.Helpers;

namespace Paarde.WinUI.Views;

public sealed partial class ReviewPanelControl : UserControl
{
    // This control's DataContext is supplied externally (ReviewView, or the Assistant
    // panel's Review tab), so ViewModel just mirrors it for x:Bind rather than resolving from DI.
    public TutorialViewModel? ViewModel { get; private set; }

    private readonly ResizablePaneHelper _paneHelper;

    // The guided flow's Review page hides this control's own Apply button: the flow footer's
    // "Apply selected changes" is the one primary action there. The Assistant panel keeps it.
    public static readonly DependencyProperty ShowApplyButtonProperty =
        DependencyProperty.Register(nameof(ShowApplyButton), typeof(bool), typeof(ReviewPanelControl), new PropertyMetadata(true));

    public bool ShowApplyButton
    {
        get => (bool)GetValue(ShowApplyButtonProperty);
        set => SetValue(ShowApplyButtonProperty, value);
    }

    public ReviewPanelControl()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(ViewModel, DataContext))
            {
                ViewModel = DataContext as TutorialViewModel;
                Bindings.Update();
            }
        };

        _paneHelper = new ResizablePaneHelper(WorkspaceGrid.ColumnDefinitions[0], App.GetService<ILocalSettingsService>(), WorkspaceLayoutSettingsKeys.ReviewFileListWidth, defaultWidth: 280);
        _paneHelper.AttachSplitter(FileListSplitter);
        Loaded += (_, _) => UiTask.Run(() => _paneHelper.RestoreAsync(), "ReviewPanelControl.Loaded");
    }
}
