using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Tests.Fakes;

// Backed by real files (SpecTodoViewModel also runs SpecFileDiscovery and File.Exists against the
// disk, so tests use a temp directory anyway), with the same conflict rule as SpecFileService and
// hooks for failures and counting.
public class FakeSpecFileService : ISpecFileService
{
    public Exception? WriteException { get; set; }

    public int ReadCount { get; private set; }

    public int WriteCount { get; private set; }

    public Task<SpecFileSnapshot> ReadAsync(string path, CancellationToken ct = default)
    {
        ReadCount++;
        return Task.FromResult(Snapshot(path));
    }

    public Task<SpecFileSnapshot> WriteAsync(SpecFileSnapshot expected, string newText, CancellationToken ct = default)
    {
        WriteCount++;
        if (WriteException is { } ex)
        {
            throw ex;
        }

        if (File.Exists(expected.Path) && File.ReadAllText(expected.Path) != expected.Text)
        {
            throw new SpecFileConflictException(Snapshot(expected.Path));
        }

        File.WriteAllText(expected.Path, newText);
        return Task.FromResult(Snapshot(expected.Path));
    }

    private static SpecFileSnapshot Snapshot(string path) =>
        new(path, File.ReadAllText(path), FileEncodingInfo.Default, File.GetLastWriteTimeUtc(path));
}
