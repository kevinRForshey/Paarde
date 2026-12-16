namespace Paarde.Presentation.Contracts.Services;

// specs/passenger-style-shell R6.1/R6.2: the centre tabs. A front end that hosts tools pages as
// tabs registers this (Avalonia does); without it, FlowGuideViewModel.OpenToolCommand navigates the
// frame as before (WinUI until passenger-style-shell T23).
public interface IWorkbenchDocuments
{
    // Opens the tools page for a page view model type as a tab, or selects its tab if it's open.
    void OpenToolPage(Type pageViewModel);

    // Selects the pinned step tab.
    void SelectStep();
}
