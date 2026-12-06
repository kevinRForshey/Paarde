using Paarde.Core.Git;

namespace Paarde.Core.Tests.Git;

public class GitStatusV2ParserTests
{
    [Fact]
    public void Parse_ReadsBranchHeadersAndEveryEntryKind()
    {
        var output = string.Join('\0',
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "# branch.upstream origin/main",
            "# branch.ab +2 -1",
            "1 .M N... 100644 100644 100644 aaa bbb src/a file.cs",
            "1 A. N... 000000 100644 100644 000 ccc src/new.cs",
            "2 R. N... 100644 100644 100644 ddd eee R100 src/renamed.cs",
            "src/old.cs",
            "u UU N... 100644 100644 100644 100644 f1 f2 f3 conflict.txt",
            "? notes/todo.md",
            "");

        var state = GitStatusV2Parser.Parse(output);

        Assert.True(state.IsRepository);
        Assert.Equal("main", state.BranchName);
        Assert.False(state.IsDetached);
        Assert.True(state.HasCommits);
        Assert.Equal("origin/main", state.Upstream);
        Assert.Equal(2, state.Ahead);
        Assert.Equal(1, state.Behind);
        Assert.Equal(5, state.Changes.Count);

        var modified = state.Changes[0];
        Assert.Equal("src/a file.cs", modified.Path);
        Assert.False(modified.IsStaged);
        Assert.True(modified.HasUnstagedChanges);

        Assert.True(state.Changes[1].IsStaged);
        Assert.Equal("A", state.Changes[1].StatusLetter);

        Assert.Equal("src/renamed.cs", state.Changes[2].Path);
        Assert.Equal("src/old.cs", state.Changes[2].OriginalPath);

        Assert.True(state.Changes[3].IsConflicted);
        Assert.True(state.Changes[4].IsUntracked);
        Assert.Equal(2, state.StagedCount);
    }

    [Fact]
    public void Parse_InitialDetachedNoUpstream()
    {
        var state = GitStatusV2Parser.Parse("# branch.oid (initial)\0# branch.head (detached)\0");

        Assert.False(state.HasCommits);
        Assert.True(state.IsDetached);
        Assert.Null(state.BranchName);
        Assert.Null(state.Upstream);
        Assert.Empty(state.Changes);
    }
}
