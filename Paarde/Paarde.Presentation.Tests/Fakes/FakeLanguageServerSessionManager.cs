using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Tests.Fakes;

public class FakeLanguageServerSessionManager : ILanguageServerSessionManager
{
    public IReadOnlyList<LspLocation> DefinitionsToReturn { get; set; } = Array.Empty<LspLocation>();

    public IReadOnlyList<LspLocation> ReferencesToReturn { get; set; } = Array.Empty<LspLocation>();

    public IReadOnlyList<LspCompletionItem> CompletionsToReturn { get; set; } = Array.Empty<LspCompletionItem>();

    public string? LastStartedWorkingDirectoryPath { get; private set; }

    public bool StopAllCalled { get; private set; }

    public event Action<string, IReadOnlyList<LspDiagnostic>>? DiagnosticsPublished;

    public IReadOnlyCollection<string> RunningLanguageIds { get; set; } = Array.Empty<string>();

    public event Action? RunningLanguageIdsChanged;

    public void RaiseRunningLanguageIdsChanged() => RunningLanguageIdsChanged?.Invoke();

    public Task StartAllAsync(string workingDirectoryPath, CancellationToken cancellationToken = default)
    {
        LastStartedWorkingDirectoryPath = workingDirectoryPath;
        return Task.CompletedTask;
    }

    public Task StopAllAsync()
    {
        StopAllCalled = true;
        return Task.CompletedTask;
    }

    public Task NotifyDocumentOpenedAsync(string filePath, string text) => Task.CompletedTask;

    public Task NotifyDocumentChangedAsync(string filePath, string text) => Task.CompletedTask;

    public Task NotifyDocumentClosedAsync(string filePath) => Task.CompletedTask;

    public Task<IReadOnlyList<LspLocation>> GetDefinitionAsync(string filePath, LspPosition position, CancellationToken cancellationToken = default) =>
        Task.FromResult(DefinitionsToReturn);

    public Task<IReadOnlyList<LspLocation>> GetReferencesAsync(string filePath, LspPosition position, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReferencesToReturn);

    // When set, answers completion/hover/outline instead of the *ToReturn values (lets a test hold
    // a request open and finish it after a newer one).
    public Func<CancellationToken, Task<IReadOnlyList<LspCompletionItem>>>? CompletionHandler { get; set; }

    public Func<CancellationToken, Task<LspDocumentSymbol?>>? DocumentSymbolsHandler { get; set; }

    public Func<CancellationToken, Task<LspHover?>>? HoverHandler { get; set; }

    public Task<IReadOnlyList<LspCompletionItem>> GetCompletionAsync(string filePath, LspPosition position, CancellationToken cancellationToken = default) =>
        CompletionHandler?.Invoke(cancellationToken) ?? Task.FromResult(CompletionsToReturn);

    public LspDocumentSymbol? DocumentSymbolsToReturn { get; set; }

    public Task<LspDocumentSymbol?> GetDocumentSymbolsAsync(string filePath, CancellationToken cancellationToken = default) =>
        DocumentSymbolsHandler?.Invoke(cancellationToken) ?? Task.FromResult(DocumentSymbolsToReturn);

    public LspHover? HoverToReturn { get; set; }

    public Task<LspHover?> GetHoverAsync(string filePath, LspPosition position, CancellationToken cancellationToken = default) =>
        HoverHandler?.Invoke(cancellationToken) ?? Task.FromResult(HoverToReturn);

    public void RaiseDiagnosticsPublished(string filePath, IReadOnlyList<LspDiagnostic> diagnostics) =>
        DiagnosticsPublished?.Invoke(filePath, diagnostics);
}
