namespace Paarde.Core.SpecImport;

/// <summary>
/// Checks the web address the user typed for a spec import (T2, R1.3, R1.4): trims it and accepts
/// only an absolute <c>http</c> or <c>https</c> address with a host.
/// </summary>
public static class SpecImportAddress
{
    /// <summary>The message for an address that isn't an absolute http/https URL (R1.4, AC-4).</summary>
    public const string InvalidAddressMessage =
        "That isn't a valid web address. Use a full address starting with http:// or https://.";

    /// <summary>The message for empty or whitespace-only input (R1.3).</summary>
    public const string EmptyAddressMessage = "Enter the web address of the page to import.";

    /// <summary>
    /// Parses <paramref name="input"/>. On success, <paramref name="url"/> is the address and
    /// <paramref name="error"/> is null; otherwise <paramref name="url"/> is null and
    /// <paramref name="error"/> is the message to show.
    /// </summary>
    public static bool TryParse(string? input, out Uri? url, out string? error)
    {
        url = null;

        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            error = EmptyAddressMessage;
            return false;
        }

        // UriKind.Absolute alone isn't enough: on Unix a rooted path parses as a file:// URI, and
        // "example.com" with no scheme must be rejected rather than guessed at.
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(parsed.Host))
        {
            error = InvalidAddressMessage;
            return false;
        }

        url = parsed;
        error = null;
        return true;
    }
}
