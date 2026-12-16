namespace Paarde.Presentation.Contracts.Services;

// specs/passenger-style-shell R6.1/R6.2: the centre tabs. A front end that hosts tools pages as
// tabs registers this (Avalonia does); without it, FlowGuideViewModel.OpenToolCommand navigates the
// frame as before (WinUI until passenger-style-shell T23).
public interface IWorkbenchDocuments
{
    // Opens the tools page for a page view model type as a tab, or selects its tab if it's open.
    // parameter goes to the page's OnNavigatedTo, as a frame navigation would pass it (Explorer
    // takes the file to open).
    void OpenToolPage(Type pageViewModel, object? parameter = null);

    // Opens a file as a tab, or selects its tab, with the caret at position when given
    // (specs/passenger-style-shell T21, R6.3).
    void OpenFile(string filePath, Paarde.Core.Models.LspPosition? position = null);

    // Selects the pinned step tab.
    void SelectStep();
}
