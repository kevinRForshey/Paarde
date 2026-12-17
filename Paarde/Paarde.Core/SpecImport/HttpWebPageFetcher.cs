using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Paarde.Core.SpecImport;

/// <summary>
/// <see cref="IWebPageFetcher"/> over <see cref="HttpClient"/> (T3, R2.1). Sends a plain GET with
/// no cookies or credentials, follows up to <see cref="MaxRedirects"/> redirects and decodes the
/// body with the response charset.
/// </summary>
public sealed class HttpWebPageFetcher : IWebPageFetcher
{
    /// <summary>The most redirects one fetch follows (design: Fetcher settings).</summary>
    public const int MaxRedirects = 10;

    private static readonly string UserAgentVersion =
        (typeof(HttpWebPageFetcher).Assembly.GetName().Version ?? new Version(1, 0, 0)).ToString(3);

    private readonly HttpClient _http;

    /// <summary>
    /// Creates the fetcher over <paramref name="http"/>. For the cookie, credential and redirect
    /// rules to hold, the client's primary handler should come from
    /// <see cref="CreatePrimaryHandler"/>.
    /// </summary>
    public HttpWebPageFetcher(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
    }

    /// <summary>
    /// The handler the fetcher's <see cref="HttpClient"/> should use: no cookie container, no
    /// credentials, and at most <see cref="MaxRedirects"/> automatic redirects.
    /// </summary>
    public static SocketsHttpHandler CreatePrimaryHandler() => new()
    {
        UseCookies = false,
        Credentials = null,
        PreAuthenticate = false,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = MaxRedirects,
        AutomaticDecompression = DecompressionMethods.All,
    };

    /// <inheritdoc />
    public async Task<FetchedPage> FetchAsync(Uri url, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(url);

        using var request = CreateRequest(url);
        using var response = await _http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        // After redirects, RequestMessage holds the last request the handler sent, so its
        // address is the page the HTML actually came from. Links are resolved against it (R3.7).
        var finalUrl = response.RequestMessage?.RequestUri ?? url;

        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType;
        var html = Decode(bytes, contentType?.CharSet);

        return new FetchedPage(url, finalUrl, html, contentType?.MediaType);
    }

    private static HttpRequestMessage CreateRequest(Uri url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Paarde", UserAgentVersion));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xhtml+xml"));
        return request;
    }

    /// <summary>
    /// Decodes the body with the charset from Content-Type, or UTF-8 when it is missing or
    /// unknown. A byte-order mark at the start of the body takes priority over both.
    /// </summary>
    private static string Decode(byte[] bytes, string? charset)
    {
        var encoding = ResolveEncoding(charset);
        using var reader = new StreamReader(
            new MemoryStream(bytes, writable: false), encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static Encoding ResolveEncoding(string? charset)
    {
        var name = charset?.Trim().Trim('"', '\'');
        if (string.IsNullOrEmpty(name))
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            // Legacy code pages such as windows-1252 are only available through the code-pages
            // provider; ask it directly rather than registering it process-wide.
            return CodePagesEncodingProvider.Instance.GetEncoding(name)
                ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
    }
}
