
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeActiveEditorContext : IActiveEditorContext
{
    public List<LspPosition?> SetCaretPositionCalls { get; } = [];

    public List<LspPosition> RequestNavigationCalls { get; } = [];

    public event Action<LspPosition?>? Changed;

    public void SetCaretPosition(LspPosition? position)
    {
        SetCaretPositionCalls.Add(position);
        Changed?.Invoke(position);
    }

    public event Action<string?, LspDocumentSymbol?>? DocumentChanged;

    public void SetActiveDocument(string? filePath, LspDocumentSymbol? documentSymbols) =>
        DocumentChanged?.Invoke(filePath, documentSymbols);

    public object? Owner { get; private set; }

    public void Claim(object owner, Action<LspPosition> navigate) => Owner = owner;

    public void Release(object owner)
    {
        if (ReferenceEquals(Owner, owner))
        {
            Owner = null;
        }
    }

    public bool IsOwnedBy(object owner) => ReferenceEquals(Owner, owner);

    public void RequestNavigation(LspPosition position) => RequestNavigationCalls.Add(position);
}
