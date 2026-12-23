using System.Diagnostics;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Services;
using Paarde.Core.Specs;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Services;

// specs/code-mode T19 (R9.6, R9.8, R9.9): runs the real git CLI against a temp repo; the git tests
// pass trivially when git isn't installed.
public sealed class WorkingTreeSnapshotTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("paarde-snapshot-").FullName;
    private readonly WorkingTreeSnapshot _snapshot = new();

    public void Dispose() => TempDirectory.Delete(_dir);

    private bool Git(params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo("git") { WorkingDirectory = _dir, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args)
            {
                info.ArgumentList.Add(a);
            }

            using var p = Process.Start(info)!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private bool MakeRepo()
    {
        if (!Git("init", "-q"))
        {
            return false;
        }

        Git("config", "user.email", "test@example.invalid");
        Git("config", "user.name", "Test");
        Git("config", "commit.gpgsign", "false");
        File.WriteAllText(Path.Combine(_dir, "a.txt"), "one\ntwo\n");
        File.WriteAllText(Path.Combine(_dir, "old-untracked.txt"), "x\n");
        Git("add", "a.txt");
        Git("commit", "-q", "-m", "init");
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "old-untracked.txt"), DateTime.UtcNow.AddHours(-1));
        return true;
    }

    [Fact]
    public void TrackedEdit_AndNewFile_AreListedWithCounts_AndNothingElse()
    {
        if (!MakeRepo())
        {
            return;
        }

        File.WriteAllText(Path.Combine(_dir, "a.txt"), "one\ntwo\nthree\n");    // dirty before start
        var snapshotRef = _snapshot.Create(_dir);
        Assert.StartsWith("git:", snapshotRef);
        Assert.Empty(_snapshot.ChangedSince(_dir, snapshotRef));

        File.WriteAllText(Path.Combine(_dir, "a.txt"), "one\n2\nthree\n");
        File.WriteAllText(Path.Combine(_dir, "b.txt"), "new\nfile\n");

        Assert.Equal(
            [new ChangedFile("a.txt", 1, 1), new ChangedFile("b.txt", 2, 0)],
            _snapshot.ChangedSince(_dir, snapshotRef));
        Assert.Equal("one\ntwo\nthree\n", _snapshot.ReadBefore(_dir, snapshotRef, "a.txt"));
        Assert.Null(_snapshot.ReadBefore(_dir, snapshotRef, "b.txt"));

        // Nothing about the repo changed: no stash entry, nothing staged.
        Assert.False(Git("rev-parse", "-q", "--verify", "refs/stash"));
    }

    [Fact]
    public void CleanTree_UsesHead()
    {
        if (!MakeRepo())
        {
            return;
        }

        var snapshotRef = _snapshot.Create(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.txt"), "one\n");

        Assert.Equal([new ChangedFile("a.txt", 0, 1)], _snapshot.ChangedSince(_dir, snapshotRef));
    }

    [Fact]
    public void AGoneCommit_FallsBackToFilesWrittenSinceTheStart()
    {
        if (!MakeRepo())
        {
            return;
        }

        var start = DateTime.UtcNow.Ticks;
        File.WriteAllText(Path.Combine(_dir, "a.txt"), "changed\n");

        var changed = _snapshot.ChangedSince(_dir, $"git:{new string('0', 40)}@{start}");

        Assert.Equal(["a.txt"], changed.Select(c => c.Path));
    }

    [Fact]
    public void OutsideGit_FilesWrittenSinceTheStartCount()
    {
        File.WriteAllText(Path.Combine(_dir, "before.txt"), "x");
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "before.txt"), DateTime.UtcNow.AddHours(-1));
        var snapshotRef = _snapshot.Create(_dir);
        Assert.StartsWith("time:", snapshotRef);

        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        Directory.CreateDirectory(Path.Combine(_dir, "obj"));
        File.WriteAllText(Path.Combine(_dir, "src", "new.cs"), "a\nb\n");
        File.WriteAllText(Path.Combine(_dir, "obj", "skip.cs"), "a");

        Assert.Equal([new ChangedFile("src/new.cs", 2, 0)], _snapshot.ChangedSince(_dir, snapshotRef));
    }
}

public sealed class TaskFileResolverTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("paarde-resolver-").FullName;

    public TaskFileResolverTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        File.WriteAllText(Path.Combine(_dir, "src", "A.cs"), "");
        File.WriteAllText(Path.Combine(_dir, "src", "B.cs"), "");
    }

    public void Dispose() => TempDirectory.Delete(_dir);

    private static TraceEntry Entry(string task, string path) => new(task, path, 1, 0, DateTimeOffset.UnixEpoch, "x");

    [Fact]
    public void TracedFiles_ComeFirst()
    {
        var files = TaskFileResolver.Resolve(_dir, "T2", "Change `src/B.cs`", [Entry("T2", "src/A.cs"), Entry("T3", "src/B.cs")]);

        Assert.Equal([Path.Combine(_dir, "src", "A.cs")], files);
    }

    [Fact]
    public void Otherwise_BacktickedPathsThatExist_InsideTheProjectOnly()
    {
        var files = TaskFileResolver.Resolve(_dir, "T2", "Change `src/B.cs`, `src/Missing.cs`, `../outside.cs` and `Foo()`", []);

        Assert.Equal([Path.Combine(_dir, "src", "B.cs")], files);
    }

    [Fact]
    public void NothingFound_IsEmpty()
    {
        Assert.Empty(TaskFileResolver.Resolve(_dir, "T2", "Tidy up", []));
    }
}
