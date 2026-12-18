namespace Paarde.Core.SpecImport;

/// <summary>
/// The single exception every step of the spec import pipeline throws (specs/online-spec-to-md
/// design.md, "Error handling"). <see cref="Failure"/> says what went wrong;
/// <see cref="StatusCode"/> is set for HTTP status failures.
/// </summary>
public sealed class SpecImportException : Exception
{
    public SpecImportException(SpecImportFailure failure, string message)
        : this(failure, message, statusCode: null, innerException: null)
    {
    }

    public SpecImportException(SpecImportFailure failure, string message, Exception? innerException)
        : this(failure, message, statusCode: null, innerException)
    {
    }

    public SpecImportException(
        SpecImportFailure failure, string message, int? statusCode, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
        StatusCode = statusCode;
    }

    /// <summary>What kind of failure this is; the view model picks the user-facing message from it.</summary>
    public SpecImportFailure Failure { get; }

    /// <summary>The HTTP status code, when the failure came from a server response (R2.4, R2.5).</summary>
    public int? StatusCode { get; }
}
