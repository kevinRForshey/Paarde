namespace Paarde.Core.SpecImport;

/// <summary>
/// A web page as the fetcher retrieved it (specs/online-spec-to-md R2.1).
/// </summary>
/// <param name="RequestedUrl">The address the user asked for.</param>
/// <param name="FinalUrl">The address after redirects; relative links are resolved against it (R3.7).</param>
/// <param name="Html">The body, already decoded using the response charset.</param>
/// <param name="ContentType">The response's media type, if the server sent one.</param>
public sealed record FetchedPage(Uri RequestedUrl, Uri FinalUrl, string Html, string? ContentType);
