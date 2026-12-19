using System.Diagnostics;
using Paarde.Core.Git;

namespace Paarde.Core.Tests.Git;

// Runs the real git CLI against a temp repo; passes trivially when git isn't installed.
public sealed class GitServiceIntegrationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("paarde-git-").FullName;
    private readonly GitService _service = new();

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    // specs/spec-closed-loop T17 (R2.6): tracked and unignored files, never ignored ones.
    [Fact]
    public async Task ListFiles_SkipsIgnoredFilesAndIsNullOutsideARepository()
    {
        if (!await _service.IsAvailableAsync())
        {
            return;
        }

        Assert.Null(await _service.ListFilesAsync(_dir));
        Assert.True((await _service.InitAsync(_dir)).Succeeded);
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        await File.WriteAllTextAsync(Path.Combine(_dir, ".gitignore"), "*.log\n");
        await File.WriteAllTextAsync(Path.Combine(_dir, "src", "a b.cs"), "x");
        await File.WriteAllTextAsync(Path.Combine(_dir, "run.log"), "x");
        await _service.StageAsync(_dir, ["src/a b.cs"]);

        var files = await _service.ListFilesAsync(_dir);

        Assert.Equal([".gitignore", "src/a b.cs"], files!.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task InitStageCommitBranch_RoundTrip()
    {
        if (!await _service.IsAvailableAsync())
        {
            return;
        }

        Assert.False((await _service.GetStateAsync(_dir)).IsRepository);
        Assert.True((await _service.InitAsync(_dir)).Succeeded);
        Configure("user.email", "test@example.invalid");
        Configure("user.name", "Test");

        await File.WriteAllTextAsync(Path.Combine(_dir, "a.txt"), "one\n");
        var state = await _service.GetStateAsync(_dir);
        Assert.False(state.HasCommits);
        Assert.True(Assert.Single(state.Changes).IsUntracked);

        Assert.True((await _service.StageAsync(_dir, ["a.txt"])).Succeeded);
        Assert.Equal(1, (await _service.GetStateAsync(_dir)).StagedCount);

        Assert.True((await _service.UnstageAsync(_dir, ["a.txt"], hasCommits: false)).Succeeded);
        Assert.Equal(0, (await _service.GetStateAsync(_dir)).StagedCount);
        Assert.True(File.Exists(Path.Combine(_dir, "a.txt")));

        await _service.StageAsync(_dir, ["a.txt"]);
        var commit = await _service.CommitAsync(_dir, "First commit\n\nBody line");
        Assert.True(commit.Succeeded, commit.Message);

        state = await _service.GetStateAsync(_dir);
        Assert.True(state.HasCommits);
        Assert.Empty(state.Changes);
        Assert.Equal("one\n", await _service.GetHeadContentAsync(_dir, "a.txt"));

        await File.WriteAllTextAsync(Path.Combine(_dir, "a.txt"), "two\n");
        await _service.StageAsync(_dir, ["a.txt"]);
        Assert.True((await _service.UnstageAsync(_dir, ["a.txt"], hasCommits: true)).Succeeded);
        Assert.Equal("two\n", await File.ReadAllTextAsync(Path.Combine(_dir, "a.txt")));

        Assert.True((await _service.CreateBranchAsync(_dir, "spec/my-feature")).Succeeded);
        Assert.Equal("spec/my-feature", (await _service.GetStateAsync(_dir)).BranchName);
        Assert.False(await _service.IsValidBranchNameAsync(_dir, "bad..name"));
    }

    private void Configure(string key, string value)
    {
        using var process = Process.Start(new ProcessStartInfo("git") { WorkingDirectory = _dir, ArgumentList = { "config", key, value } })!;
        process.WaitForExit();
    }
}
