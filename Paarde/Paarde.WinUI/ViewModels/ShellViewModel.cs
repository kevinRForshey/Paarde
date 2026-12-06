using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Xaml.Navigation;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.WinUI.Helpers;
using Paarde.WinUI.Contracts.Services;
using Paarde.WinUI.Views;

namespace Paarde.WinUI.ViewModels;

// WinUI counterpart of Paarde.Avalonia's ShellViewModel: keeps NavigationView's selection and back
// button in sync with the Frame, and owns the shell-level singletons. Each shell's nav sync is
// framework-specific, so this deliberately isn't shared (specs/winui-frontend, out of scope).
public partial class ShellViewModel : ObservableRecipient
{
    // Partial properties rather than Paarde.Avalonia's [ObservableProperty] fields: in a WinUI project
    // the toolkit flags fields (MVVMTK0045) since only properties get CsWinRT's marshalling code.
    [ObservableProperty]
    public partial bool IsBackEnabled { get; set; }

    [ObservableProperty]
    public partial object? Selected { get; set; }

    public IFrameNavigationService NavigationService
    {
        get;
    }

    public INavigationViewService NavigationViewService
    {
        get;
    }

    // The persistent Build/Run/Stop toolbar - a singleton
    // handed in here rather than created by this ViewModel, so it's the same instance regardless of
    // how many times ShellView/ShellViewModel themselves get recreated.
    public RunPanelViewModel RunPanelViewModel
    {
        get;
    }

    // The status bar - same "singleton handed in" shape.
    public StatusBarViewModel StatusBarViewModel
    {
        get;
    }

    // The output dock - same "singleton handed in" shape. Taking it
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

    // Epic 35: the guided flow's step rail (above the page), guidance band (under the rail) and
    // Back/Next footer (below the page) - the same singletons Paarde.Avalonia's shell uses.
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

    public ShellViewModel(
        IFrameNavigationService navigationService,
        INavigationViewService navigationViewService,
        RunPanelViewModel runPanelViewModel,
        StatusBarViewModel statusBarViewModel,
        WorkbenchDockViewModel workbenchDockViewModel,
        QuickOpenViewModel quickOpenViewModel,
        CommandPaletteViewModel commandPaletteViewModel,
        SymbolQuickPickViewModel symbolQuickPickViewModel,
        IFlowCoordinator flowCoordinator,
        FlowRailViewModel flowRail,
        FlowGuideViewModel flowGuide,
        FlowFooterViewModel flowFooter)
    {
        FlowCoordinator = flowCoordinator;
        FlowRail = flowRail;
        FlowGuide = flowGuide;
        FlowFooter = flowFooter;
        NavigationService = navigationService;
        NavigationService.Navigated += OnNavigated;
        NavigationViewService = navigationViewService;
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

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        IsBackEnabled = NavigationService.CanGoBack;

        // Epic 35: tell the flow which page is showing, so the rail, guide, footer and current step
        // follow navigation from anywhere (nav pane, palette, Back) - not just the flow's own buttons.
        FlowCoordinator.SetActivePage(NavigationService.Frame?.GetPageViewModel());

        if (e.SourcePageType == typeof(SettingsView))
        {
            Selected = NavigationViewService.SettingsItem;
            return;
        }

        var selectedItem = NavigationViewService.GetSelectedItem(e.SourcePageType);
        if (selectedItem != null)
        {
            Selected = selectedItem;
        }
    }
}
