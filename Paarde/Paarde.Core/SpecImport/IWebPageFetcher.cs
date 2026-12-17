namespace Paarde.Core.SpecImport;

/// <summary>
/// Retrieves the HTML of a web page for the spec import (R2.1). Implementations throw
/// <see cref="SpecImportException"/> for failures the user should see.
/// </summary>
public interface IWebPageFetcher
{
    /// <summary>Fetches <paramref name="url"/> and returns the decoded page.</summary>
    Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct);
}
