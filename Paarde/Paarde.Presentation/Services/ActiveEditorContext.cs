using Paarde.Presentation.Contracts.Services;

using Paarde.Core.Models;

namespace Paarde.Presentation.Services;

public class ActiveEditorContext : IActiveEditorContext
{
    public event Action<LspPosition?>? Changed;

    public void SetCaretPosition(LspPosition? position) => Changed?.Invoke(position);

    public event Action<string?, LspDocumentSymbol?>? DocumentChanged;

    public void SetActiveDocument(string? filePath, LspDocumentSymbol? documentSymbols) =>
        DocumentChanged?.Invoke(filePath, documentSymbols);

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
        SetActiveDocument(null, null);
    }

    public bool IsOwnedBy(object owner) => ReferenceEquals(_owner, owner);

    public void RequestNavigation(LspPosition position) => _navigate?.Invoke(position);
}
