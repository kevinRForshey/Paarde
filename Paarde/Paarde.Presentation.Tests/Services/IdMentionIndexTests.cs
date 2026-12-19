using System.Diagnostics;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;

namespace Paarde.Presentation.Tests.Services;

// specs/spec-closed-loop T17 (R2.6, NFR-2).
public sealed class IdMentionIndexTests : IDisposable
{
    private static readonly IReadOnlySet<string> Ids = new HashSet<string> { "R1", "R1.2", "T3" };
    private readonly string _root = Directory.CreateTempSubdirectory("paarde-mentions-").FullName;
    private readonly FakeGitService _git = new();
    private readonly IdMentionIndex _index;

    public IdMentionIndexTests() => _index = new IdMentionIndex(_git);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string SpecFolder => Path.Combine(_root, "specs", "login");

    private void Write(string relativePath, string text)
    {
        var full = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private async Task<List<string>> ScanAsync()
    {
        await _index.ScanAsync(_root, SpecFolder, Ids);
        return _index.Mentions.Select(m => $"{m.Id} {m.Path}:{m.Line}{(m.IsTest ? " test" : "")}").ToList();
    }

    [Fact]
    public async Task WalksTheFolderSkippingBuildOutputBinariesBigFilesAndTheSpecItself()
    {
        Write("src/Login.cs", "// R1.2\nclass Login {}\n");
        Write("Login.Tests/LoginTests.cs", "void R1_2_Works() {} // T3\n");
        Write("README.md", "See R1.\n");
        Write("bin/Debug/Login.cs", "// R1\n");
        Write("obj/x.cs", "// R1\n");
        Write("web/node_modules/a/index.js", "// R1\n");
        Write(".git/HEAD", "R1\n");
        Write("specs/login/requirements.md", "- **R1** Sign in.\n");
        Write("specs/login/tasks.md", "- [ ] T3 Do it (R1)\n");
        Write("assets/logo.bin", "R1\0binary");
        Write("big.md", "R1\n" + new string('x', (int)IdMentionIndex.MaxFileBytes));

        var mentions = await ScanAsync();

        Assert.Equal(["R1.2 Login.Tests/LoginTests.cs:1 test", "T3 Login.Tests/LoginTests.cs:1 test", "R1 README.md:1", "R1.2 src/Login.cs:1"], mentions);
    }

    [Fact]
    public async Task InARepositoryOnlyGitsFilesAreScanned()
    {
        Write("src/A.cs", "// R1\n");
        Write("src/Ignored.cs", "// R1\n");
        Write("obj/B.cs", "// R1\n");
        _git.ListedFiles = ["src/A.cs", "obj/B.cs", "src/Deleted.cs"];

        Assert.Equal(["R1 src/A.cs:1"], await ScanAsync());
    }

    [Fact]
    public async Task NoIdsMeansNoScan()
    {
        Write("a.md", "R1");

        await _index.ScanAsync(_root, SpecFolder, new HashSet<string>());

        Assert.Empty(_index.Mentions);
    }

    [Fact]
    public async Task ScanCompletedIsRaisedAfterMentionsAreSet()
    {
        Write("a.md", "R1");
        var seen = -1;
        _index.ScanCompleted += (_, _) => seen = _index.Mentions.Count;

        await ScanAsync();

        Assert.Equal(1, seen);
        Assert.False(_index.IsScanning);
    }

    [Fact]
    public async Task ACancelledScanKeepsThePreviousResult()
    {
        Write("a.md", "R1");
        await ScanAsync();
        Write("b.md", "R1");
        var completed = 0;
        _index.ScanCompleted += (_, _) => completed++;

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await _index.ScanAsync(_root, SpecFolder, Ids, cancelled.Token);

        Assert.Single(_index.Mentions);
        Assert.Equal(0, completed);
        Assert.False(_index.IsScanning);
    }

    [Fact]
    public async Task TwentyThousandSmallFilesAreScannedInUnderFiveSeconds() // NFR-2
    {
        for (var folder = 0; folder < 100; folder++)
        {
            var dir = Directory.CreateDirectory(Path.Combine(_root, "src", $"m{folder}")).FullName;
            for (var file = 0; file < 200; file++)
            {
                File.WriteAllText(Path.Combine(dir, $"F{file}.cs"),
                    file % 50 == 0 ? $"// covers R1.2\nclass F{file} {{ }}\n" : $"namespace M{folder};\nclass F{file} {{ int R1 = 1; }}\n");
            }
        }

        var watch = Stopwatch.StartNew();
        await _index.ScanAsync(_root, SpecFolder, Ids);
        watch.Stop();

        Assert.Equal(400, _index.Mentions.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Took {watch.Elapsed.TotalSeconds:0.00} s");
    }
}
