using Paarde.Core.Models;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Contracts.Services;

// StatusBarViewModel is a DI singleton, not a page ViewModel, so
// it has no INavigationAware.OnNavigatedTo to read a focused CodeEditor's caret position from -
// this is the one place every CodeEditor host (ExplorerView, TutorialDetailControl) reports its own
// caret position to whenever its editor has focus, without StatusBarViewModel needing to know any
// of those hosts exist. Mirrors IWorkingDirectoryContext's shape exactly.
public interface IActiveEditorContext
{
    event Action<LspPosition?>? Changed;

    void SetCaretPosition(LspPosition? position);

    // The same "whichever CodeEditor host currently has focus
    // reports here" shape as Changed/SetCaretPosition above, so SymbolQuickPickViewModel (a DI
    // singleton, like StatusBarViewModel) can read the focused tab's own file/outline and jump
    // its caret without depending on the page-scoped ExplorerViewModel.
    event Action<string?, LspDocumentSymbol?>? DocumentChanged;

    void SetActiveDocument(string? filePath, LspDocumentSymbol? documentSymbols);

    // specs/code-mode T12 (R5.2): the owning editor's file (from SetActiveDocument) and selection,
    // which the Code session's prompt shows as context chips. Release clears both.
    string? FilePath { get; }

    EditorSelection? Selection { get; }

    event Action? SelectionChanged;

    void SetSelection(EditorSelection? selection);

    // The focused editor claims the context, replacing whichever editor held it; navigate is how
    // RequestNavigation (Go to Symbol's jump) reaches it. Release does nothing unless owner still
    // holds it, and then clears the caret readout and the document. Owner is the editor host
    // (each front end's ExplorerFileTabControl), so ownership lives here rather than in a static
    // on the control.
    void Claim(object owner, Action<LspPosition> navigate);

    void Release(object owner);

    bool IsOwnedBy(object owner);

    // Moves the owning editor's caret; nothing happens when no editor holds the context.
    void RequestNavigation(LspPosition position);
}
