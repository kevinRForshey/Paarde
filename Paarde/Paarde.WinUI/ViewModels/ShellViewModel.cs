using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Xaml.Navigation;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;
using Paarde.WinUI.Contracts.Services;
using Paarde.WinUI.Helpers;

namespace Paarde.WinUI.ViewModels;

// WinUI counterpart of Paarde.Avalonia's ShellViewModel: owns the shell-level singletons and tells
// the flow which page the frame shows. specs/passenger-style-shell T23: the workbench (toolbar, tool
// window strips and sides, centre tabs, Flow tree) replaces the NavigationView, as in Avalonia.
public partial class ShellViewModel : ObservableRecipient
{
    // Partial property rather than Paarde.Avalonia's [ObservableProperty] field: in a WinUI project
    // the toolkit flags fields (MVVMTK0045) since only properties get CsWinRT's marshalling code.
    [ObservableProperty]
    public partial bool IsBackEnabled { get; set; }

    private readonly IPageService _pageService;
    private readonly IDialogService _dialogService;

    public IFrameNavigationService NavigationService
    {
        get;
    }

    // The persistent Build/Run/Stop group - a singleton handed in here rather than created by this
    // ViewModel, so it's the same instance regardless of how many times ShellView/ShellViewModel
    // themselves get recreated.
    public RunPanelViewModel RunPanelViewModel
    {
        get;
    }

    // The status bar - same "singleton handed in" shape.
    public StatusBarViewModel StatusBarViewModel
    {
        get;
    }

    // The bottom panel's Build/Run/Problems/Terminal - same "singleton handed in" shape. Taking it
    // here is also what constructs it (and so DiagnosticsAggregator's subscription) before any page
    // navigates.
    public WorkbenchDockViewModel WorkbenchDockViewModel
    {
        get;
    }

    // The Quick Open popup.
    public QuickOpenViewModel QuickOpenViewModel
    {
        get;
    }

    // The command palette popup.
    public CommandPaletteViewModel CommandPaletteViewModel
    {
        get;
    }

    // Go to Symbol in File popup.
    public SymbolQuickPickViewModel SymbolQuickPickViewModel
    {
        get;
    }

    // Epic 35: the guided flow's stepper (in the toolbar), guidance band and Back/Next action bar
    // (in the step tab) - the same singletons Paarde.Avalonia's shell uses.
    public FlowRailViewModel FlowRail
    {
        get;
    }

    public FlowGuideViewModel FlowGuide
    {
        get;
    }

    public FlowFooterViewModel FlowFooter
    {
        get;
    }

    public IFlowCoordinator FlowCoordinator
    {
        get;
    }

    // specs/passenger-style-shell (R9.3, T23): toolbar, tool window strips and sides, centre tabs,
    // the Flow tree.
    public MainToolbarViewModel Toolbar
    {
        get;
    }

    public WorkbenchLayoutViewModel Layout
    {
        get;
    }

    public WorkbenchDocumentsViewModel Documents
    {
        get;
    }

    public FlowTreeViewModel FlowTree
    {
        get;
    }

    public ShellViewModel(
        IFrameNavigationService navigationService,
        RunPanelViewModel runPanelViewModel,
        StatusBarViewModel statusBarViewModel,
        WorkbenchDockViewModel workbenchDockViewModel,
        QuickOpenViewModel quickOpenViewModel,
        CommandPaletteViewModel commandPaletteViewModel,
        SymbolQuickPickViewModel symbolQuickPickViewModel,
        IFlowCoordinator flowCoordinator,
        FlowRailViewModel flowRail,
        FlowGuideViewModel flowGuide,
        FlowFooterViewModel flowFooter,
        MainToolbarViewModel toolbar,
        WorkbenchLayoutViewModel layout,
        WorkbenchDocumentsViewModel documents,
        FlowTreeViewModel flowTree,
        ToolWindowBadges badges,
        IPageService pageService,
        IDialogService dialogService)
    {
        _pageService = pageService;
        _dialogService = dialogService;
        Toolbar = toolbar;
        Layout = layout;
        Documents = documents;
        FlowTree = flowTree;

        // Resolved here only so the badges start following their sources (R2.5).
        _ = badges;

        FlowCoordinator = flowCoordinator;
        FlowRail = flowRail;
        FlowGuide = flowGuide;
        FlowFooter = flowFooter;
        NavigationService = navigationService;
        NavigationService.Navigated += OnNavigated;
        RunPanelViewModel = runPanelViewModel;
        StatusBarViewModel = statusBarViewModel;
        WorkbenchDockViewModel = workbenchDockViewModel;
        QuickOpenViewModel = quickOpenViewModel;
        CommandPaletteViewModel = commandPaletteViewModel;
        SymbolQuickPickViewModel = symbolQuickPickViewModel;

        // Wired here, not through DI constructor injection between the two
        // singletons, since that would be a circular dependency the container can't resolve.
        quickOpenViewModel.AttachCommandPalette(commandPaletteViewModel);
        commandPaletteViewModel.AttachQuickOpen(quickOpenViewModel);
    }

    // R6.2: a tool page's tab shows the view the frame would have shown for it.
    public Type PageViewType(Type pageViewModel) => _pageService.GetPageType(pageViewModel.FullName!);

    // Closing a tab with unsaved edits asks first, with the words leaving a step page uses.
    public Task<bool> ConfirmCloseUnsavedAsync() => _dialogService.ConfirmAsync(
        "Discard unsaved edits?",
        "You have unsaved edits on this page. Closing it now will discard them.",
        "Close without saving",
        "Stay");

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        IsBackEnabled = NavigationService.CanGoBack;

        // Epic 35: tell the flow which page is showing, so the stepper, guide, action bar and
        // current step follow navigation from anywhere (palette, Back) - not just the flow's own
        // buttons.
        FlowCoordinator.SetActivePage(NavigationService.Frame?.GetPageViewModel());

        // R5.6: only flow pages reach the frame now, so a frame navigation brings the step tab
        // forward (a step chosen on the toolbar or in the Flow tree while Settings is showing).
        Documents.SelectStep();
    }
}
