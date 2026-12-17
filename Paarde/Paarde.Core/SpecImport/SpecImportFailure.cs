namespace Paarde.Core.SpecImport;

/// <summary>
/// Every way importing a spec from a web address can fail (specs/online-spec-to-md design.md,
/// "Error handling"). The view model maps each value to the message the user sees.
/// </summary>
public enum SpecImportFailure
{
    /// <summary>The address is empty, malformed, or not http/https (R1.4).</summary>
    InvalidAddress,

    /// <summary>DNS failure, connection refused or TLS error (R2.3).</summary>
    Unreachable,

    /// <summary>The server didn't respond within the time limit (R2.3).</summary>
    Timeout,

    /// <summary>The server returned an error status; see <see cref="SpecImportException.StatusCode"/> (R2.4).</summary>
    HttpStatus,

    /// <summary>The page needs a sign-in that Paarde can't do (R2.5).</summary>
    AuthenticationRequired,

    /// <summary>The response isn't text/html or application/xhtml+xml (R2.6).</summary>
    NotHtml,

    /// <summary>The response body is larger than the size cap (R2.1).</summary>
    TooLarge,

    /// <summary>No readable text was left after extraction (R2.6).</summary>
    NoReadableContent,

    /// <summary>The spec name is empty or not a valid folder name (R4.4).</summary>
    InvalidName,

    /// <summary>A spec folder with that name exists and no replace was confirmed (R4.7).</summary>
    AlreadyExists,

    /// <summary>Writing or renaming the spec folder failed (R4.8).</summary>
    SaveFailed,
}
