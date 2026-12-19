using Paarde.Core.Specs;

namespace Paarde.Presentation.Contracts.Services;

// specs/spec-closed-loop R2.3, R2.6: the open spec's IDs as named in the project's source and test
// files, found by a background scan.
public interface IIdMentionIndex
{
    IReadOnlyList<IdMention> Mentions { get; }

    bool IsScanning { get; }

    // Cancels any scan in progress and starts another. Returns when this scan finishes, or at once
    // when a newer scan or Cancel replaces it (then Mentions keeps the previous result).
    Task ScanAsync(string projectRoot, string specFolderPath, IReadOnlySet<string> ids, CancellationToken cancellationToken = default);

    void Cancel();

    // Raised on a background thread after a scan finishes and Mentions holds its result.
    event EventHandler? ScanCompleted;
}
