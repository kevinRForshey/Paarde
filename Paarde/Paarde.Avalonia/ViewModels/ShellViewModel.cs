using Paarde.Avalonia.Contracts.Services;

using CommunityToolkit.Mvvm.ComponentModel;

using FluentAvalonia.UI.Navigation;
using Paarde.Avalonia.Helpers;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.ViewModels;

public partial class ShellViewModel : ObservableRecipient
{
    [ObservableProperty]
    private bool isBackEnabled;

    public IFrameNavigationService NavigationService
    {
        get;
    }

    // The persistent Build/Run/Stop toolbar
    // (design.md "Shell placement") - a singleton handed in here rather than created by this
    // ViewModel, so it's the same instance regardless of how many times ShellView/ShellViewModel
    // themselves get recreated.
    public RunPanelViewModel RunPanelViewModel
    {
        get;
    }

    // The status bar - same "singleton handed in, not created here"
    // shape as RunPanelViewModel above, for the same reason.
    public StatusBarViewModel StatusBarViewModel
    {
        get;
    }

    // The output dock (Build/Run/Problems/Terminal tabs) - same
    // "singleton handed in, not created here" shape as RunPanelViewModel/StatusBarViewModel above.
    public WorkbenchDockViewModel WorkbenchDockViewModel
    {
        get;
    }

    // The Quick Open popup - same "singleton handed in, not created here" shape
    // as RunPanelViewModel/StatusBarViewModel/WorkbenchDockViewModel above.
    public QuickOpenViewModel QuickOpenViewModel
    {
        get;
    }

    // The command palette popup - same "singleton handed in, not created here"
    // shape as the other ShellViewModel-owned singletons above.
    public CommandPaletteViewModel CommandPaletteViewModel
    {
        get;
    }

    // Go to Symbol in File popup - same "singleton handed in, not
    // created here" shape as the other ShellViewModel-owned singletons above.
    public SymbolQuickPickViewModel SymbolQuickPickViewModel
    {
        get;
    }

    // Epic 35: the guided flow's step rail (above the page) and Back/Next footer (below it).
    public FlowRailViewModel FlowRail
    {
        get;
    }

    public FlowFooterViewModel FlowFooter
    {
        get;
    }

    // The guidance band under the rail: step title, what to do here, sub-stage progress.
    public FlowGuideViewModel FlowGuide
    {
        get;
    }

    public IFlowCoordinator FlowCoordinator => _flowCoordinator;

    // specs/tool-window-shell (R9.3): the workbench replaces the NavigationView - toolbar,
    // tool window strips and sides, centre tabs, the Flow tree.
    public MainToolbarViewModel Toolbar { get; }

    public WorkbenchLayoutViewModel Layout { get; }

    public WorkbenchDocumentsViewModel Documents { get; }

    public FlowTreeViewModel FlowTree { get; }

    private readonly IFlowCoordinator _flowCoordinator;
    private readonly IPageService _pageService;
    private readonly IDialogService _dialogService;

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
        FlowFooterViewModel flowFooter,
        FlowGuideViewModel flowGuide,
        MainToolbarViewModel toolbar,
        WorkbenchLayoutViewModel layout,
        WorkbenchDocumentsViewModel documents,
        FlowTreeViewModel flowTree,
        ToolWindowBadges badges,
        IPageService pageService,
        IDialogService dialogService,
        ShellShortcutRouter shortcuts,
        CodeStartViewModel codeStart)
    {
        Shortcuts = shortcuts;
        CodeStart = codeStart;
        _pageService = pageService;
        _dialogService = dialogService;
        Toolbar = toolbar;
        Layout = layout;
        Documents = documents;
        FlowTree = flowTree;

        // Resolved here only so the badges start following their sources (R2.5).
        _ = badges;

        FlowGuide = flowGuide;
        _flowCoordinator = flowCoordinator;
        FlowRail = flowRail;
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

    // specs/code-mode T10: the mode-aware gestures (Ctrl+Shift+M, and Alt+0…5 from Code mode).
    public ShellShortcutRouter Shortcuts { get; }

    // specs/code-mode T9: the page Code mode's centre shows with no file open.
    public CodeStartViewModel CodeStart { get; }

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

        // Epic 35: tell the flow which page is showing, so the rail, footer and current step follow
        // navigation from anywhere (nav pane, palette, Back) - not just the flow's own buttons.
        _flowCoordinator.SetActivePage(NavigationService.Frame?.GetPageViewModel());

        // R5.6: only flow pages reach the frame now, so a frame navigation brings the step tab
        // forward (a step chosen on the toolbar or in the Flow tree while Settings is showing).
        Documents.SelectStep();
    }
}
