
using Paarde.Core.Models;
using Paarde.Presentation.Models;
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
        Selection = selection;
        SelectionChanged?.Invoke();
    }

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
