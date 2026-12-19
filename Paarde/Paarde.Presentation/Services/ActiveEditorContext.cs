using Paarde.Presentation.Contracts.Services;

using Paarde.Core.Models;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.Services;

public class ActiveEditorContext : IActiveEditorContext
{
    public event Action<LspPosition?>? Changed;

    public void SetCaretPosition(LspPosition? position) => Changed?.Invoke(position);

    public event Action<string?, LspDocumentSymbol?>? DocumentChanged;

    public void SetActiveDocument(string? filePath, LspDocumentSymbol? documentSymbols)
    {
        FilePath = filePath;
        DocumentChanged?.Invoke(filePath, documentSymbols);
    }

    public string? FilePath { get; private set; }

    public EditorSelection? Selection { get; private set; }

    public event Action? SelectionChanged;

    public void SetSelection(EditorSelection? selection)
    {
        if (selection == Selection)
        {
            return;
        }

        Selection = selection;
        SelectionChanged?.Invoke();
    }

    private object? _owner;
    private Action<LspPosition>? _navigate;

    public void Claim(object owner, Action<LspPosition> navigate)
    {
        _owner = owner;
        _navigate = navigate;
    }

    public void Release(object owner)
    {
        if (!IsOwnedBy(owner))
        {
            return;
        }

        _owner = null;
        _navigate = null;
        SetCaretPosition(null);
        SetSelection(null);
        SetActiveDocument(null, null);
    }

    public bool IsOwnedBy(object owner) => ReferenceEquals(_owner, owner);

    public void RequestNavigation(LspPosition position) => _navigate?.Invoke(position);
}
