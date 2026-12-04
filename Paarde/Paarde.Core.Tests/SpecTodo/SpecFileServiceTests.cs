using System.Text;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Services;
using Paarde.Core.SpecTodo;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.SpecTodo;

// specs/spec-todo T6, T7: SpecFileService and SpecFileDiscovery.
public class SpecFileServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;
    private readonly SpecFileService _service = new();

    public void Dispose() => TempDirectory.Delete(_dir);

    private string WriteBytes(string relative, byte[] bytes)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string WriteText(string relative, string text = "# x\n") => WriteBytes(relative, Encoding.UTF8.GetBytes(text));

    public static TheoryData<string> Encodings => new() { "utf8", "utf8bom", "utf16le", "utf16be" };

    private static Encoding EncodingFor(string name) => name switch
    {
        "utf8" => new UTF8Encoding(false),
        "utf8bom" => new UTF8Encoding(true),
        "utf16le" => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
        "utf16be" => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task CheckingAnItemPreservesEncodingBomAndLineEndings(string encodingName)
    {
        var encoding = EncodingFor(encodingName);
        const string text = "# Plan — ü\r\n\r\n- [ ] a\r\n- [x] b";
        var original = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();
        var path = WriteBytes("spec.md", original);

        var snapshot = await _service.ReadAsync(path);
        Assert.Equal(text, snapshot.Text);

        var doc = SpecParser.Parse(snapshot.Text);
        new SpecEditor(doc).SetChecked(doc.AllItems().First(), true);
        var saved = await _service.WriteAsync(snapshot, SpecSerializer.Serialize(doc));

        var expected = encoding.GetPreamble().Concat(encoding.GetBytes(text.Replace("- [ ] a", "- [x] a"))).ToArray();
        Assert.Equal(expected, await File.ReadAllBytesAsync(path));
        Assert.Equal(saved.Text, (await _service.ReadAsync(path)).Text);
        Assert.Single(Directory.GetFiles(_dir)); // no leftover temp file
    }

    [Fact]
    public async Task UnchangedTextRoundTripsByteForByte()
    {
        var original = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("- [ ] a\n\n")).ToArray();
        var path = WriteBytes("spec.md", original);
        var snapshot = await _service.ReadAsync(path);
        await _service.WriteAsync(snapshot, SpecSerializer.Serialize(SpecParser.Parse(snapshot.Text)));
        Assert.Equal(original, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task WriteThrowsConflictWhenTheFileChangedOnDisk()
    {
        var path = WriteText("spec.md", "- [ ] a\n");
        var snapshot = await _service.ReadAsync(path);
        await File.WriteAllTextAsync(path, "- [ ] a\n- [ ] external\n");

        var ex = await Assert.ThrowsAsync<SpecFileConflictException>(() => _service.WriteAsync(snapshot, "- [x] a\n"));
        Assert.Equal("- [ ] a\n- [ ] external\n", ex.Current.Text);
        Assert.Equal("- [ ] a\n- [ ] external\n", await File.ReadAllTextAsync(path));

        // Overwriting after the user confirms: write against the current snapshot.
        await _service.WriteAsync(ex.Current, "- [x] a\n");
        Assert.Equal("- [x] a\n", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task WriteRefusesReadOnlyFiles()
    {
        var path = WriteText("spec.md", "- [ ] a\n");
        var snapshot = await _service.ReadAsync(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.WriteAsync(snapshot, "- [x] a\n"));
        File.SetAttributes(path, FileAttributes.Normal);
        Assert.Equal("- [ ] a\n", await File.ReadAllTextAsync(path));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task WriteRecreatesADeletedFile()
    {
        var path = WriteText("spec.md", "- [ ] a\n");
        var snapshot = await _service.ReadAsync(path);
        File.Delete(path);
        await _service.WriteAsync(snapshot, "- [x] a\n");
        Assert.Equal("- [x] a\n", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void DiscoveryFindsRootFilesAndSpecFoldersInOrder()
    {
        WriteText("ROADMAP.md");
        WriteText("todo.md");
        WriteText("README.md");
        WriteText("specs/b/tasks.md");
        WriteText("specs/a/tasks.md");
        WriteText("specs/a/design.md");
        WriteText("specs/a/notes.txt");
        WriteText(".kiro/specs/k/tasks.md");
        WriteText("docs/SPEC.md");
        WriteText("specs/ignored/tasks.md");
        WriteText(".gitignore", "specs/ignored/\n");

        var found = SpecFileDiscovery.Discover(_dir)
            .Select(p => Path.GetRelativePath(_dir, p).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();

        Assert.Equal(
            [".kiro/specs/k/tasks.md", "specs/a/tasks.md", "specs/b/tasks.md", "specs/a/design.md", "ROADMAP.md", "todo.md"],
            found);
    }

    [Fact]
    public void DiscoverAllFindsMarkdownInEverySubfolderRankedAndFiltered()
    {
        WriteText("notes.md");
        WriteText("TODO.md");
        WriteText("docs/deep/nested/guide.markdown");
        WriteText("specs/demo/design.md");
        WriteText("specs/demo/tasks.md");
        WriteText("other/tasks.md");
        WriteText("readme.txt");
        WriteText("node_modules/pkg/README.md");
        WriteText("bin/Debug/x.md");
        WriteText(".hidden/secret.md");
        WriteText(".kiro/specs/k/tasks.md");
        WriteText("ignored/skip.md");
        WriteText(".gitignore", "ignored/\n");

        var found = SpecFileDiscovery.DiscoverAll(_dir)
            .Select(p => Path.GetRelativePath(_dir, p).Replace('\\', '/'))
            .ToList();

        Assert.Equal(
            [
                ".kiro/specs/k/tasks.md", "other/tasks.md", "specs/demo/tasks.md",
                "specs/demo/design.md",
                "TODO.md",
                "docs/deep/nested/guide.markdown", "notes.md",
            ],
            found);
    }

    [Fact]
    public void DiscoverAllHandlesMissingDirectories()
    {
        Assert.Empty(SpecFileDiscovery.DiscoverAll(Path.Combine(_dir, "nope")));
        Assert.Empty(SpecFileDiscovery.DiscoverAll(string.Empty));
    }

    [Fact]
    public void DiscoveryHandlesMissingDirectories()
    {
        Assert.Empty(SpecFileDiscovery.Discover(Path.Combine(_dir, "nope")));
        Assert.Empty(SpecFileDiscovery.Discover(string.Empty));
        Assert.Empty(SpecFileDiscovery.Discover(_dir));
    }
}
