using Paarde.Core.Models;

namespace Paarde.Core.Contracts.Services;

// A spec file as read from disk (specs/spec-todo R6.3, R7.3). Text has any BOM stripped; the
// Encoding re-emits it on write.
public sealed record SpecFileSnapshot(string Path, string Text, FileEncodingInfo Encoding, DateTime LastWriteUtc);

// Reads and writes Spec ToDo files losslessly.
public interface ISpecFileService
{
    Task<SpecFileSnapshot> ReadAsync(string path, CancellationToken ct = default);

    // Writes newText with expected's encoding / BOM, atomically. Throws SpecFileConflictException
    // when the file's current text differs from expected.Text (R7.3), so callers never overwrite
    // an external change blindly; UnauthorizedAccessException for a read-only file.
    Task<SpecFileSnapshot> WriteAsync(SpecFileSnapshot expected, string newText, CancellationToken ct = default);
}

public sealed class SpecFileConflictException(SpecFileSnapshot current)
    : IOException($"'{current.Path}' was changed on disk since it was loaded.")
{
    public SpecFileSnapshot Current { get; } = current;
}
