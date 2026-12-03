using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;

namespace Paarde.Core.Services;

// specs/spec-todo R6.3, R6.7, R7.3: encoding-preserving, conflict-checked, atomic spec writes.
public sealed class SpecFileService : ISpecFileService
{
    public async Task<SpecFileSnapshot> ReadAsync(string path, CancellationToken ct = default)
    {
        var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        var encoding = FileEncodingDetector.DetectEncoding(bytes);
        var preamble = StartsWithPreamble(bytes, encoding.GetPreamble()) ? encoding.GetPreamble().Length : 0;
        var text = encoding.GetString(bytes, preamble, bytes.Length - preamble);
        return new SpecFileSnapshot(
            path,
            text,
            new FileEncodingInfo(encoding, FileEncodingDetector.DetectNewLine(text)),
            File.GetLastWriteTimeUtc(path));
    }

    public async Task<SpecFileSnapshot> WriteAsync(SpecFileSnapshot expected, string newText, CancellationToken ct = default)
    {
        var path = expected.Path;
        var exists = File.Exists(path);
        if (exists)
        {
            var current = await ReadAsync(path, ct).ConfigureAwait(false);
            if (!string.Equals(current.Text, expected.Text, StringComparison.Ordinal))
            {
                throw new SpecFileConflictException(current);
            }

            // On Unix a rename replaces a read-only file without complaint; refuse explicitly (R6.7).
            if (new FileInfo(path).IsReadOnly)
            {
                throw new UnauthorizedAccessException($"'{path}' is read-only.");
            }
        }

        var encoding = expected.Encoding.Encoding;
        var preamble = encoding.GetPreamble();
        var body = encoding.GetBytes(newText);
        var bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temp = Path.Combine(directory, $"{Path.GetFileName(path)}.{Path.GetRandomFileName()}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
            if (exists)
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
                }

                File.Replace(temp, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, path, overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (IOException)
                {
                    // Best effort; the write itself already failed or succeeded.
                }
            }
        }

        return new SpecFileSnapshot(path, newText, expected.Encoding, File.GetLastWriteTimeUtc(path));
    }

    private static bool StartsWithPreamble(byte[] bytes, byte[] preamble) =>
        preamble.Length > 0 && bytes.AsSpan().StartsWith(preamble);
}
