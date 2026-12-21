using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T17 (R8.2).
public sealed class ChatSpecSeedTests
{
    [Fact]
    public void Build_ListsThePromptsAndFiles_AndNamesTheSpecFromTheFirstPrompt()
    {
        var (name, description) = ChatSpecSeed.Build(["Add a login page", "Make it\nremember me"], ["src/Login.cs"]);

        Assert.Equal("add-a-login-page", name);
        Assert.Equal("What was asked:\n- Add a login page\n- Make it remember me\n\nFiles involved:\n- `src/Login.cs`", description);
    }

    [Fact]
    public void Build_LeavesOutAnEmptyFilesList()
    {
        var (_, description) = ChatSpecSeed.Build(["Fix the crash"], []);

        Assert.Equal("What was asked:\n- Fix the crash", description);
    }

    [Fact]
    public void Build_WithNothing_IsEmpty()
    {
        Assert.Equal((string.Empty, string.Empty), ChatSpecSeed.Build([], []));
    }
}

public sealed class AgentChatLogTests
{
    [Fact]
    public void ChangedFiles_DropAnUndoneApply_AndRepeats()
    {
        var log = new AgentChatLog();
        log.RecordApplied(["A.cs", "B.cs"]);
        log.RecordApplied(["B.cs", "C.cs"]);
        Assert.Equal(["A.cs", "B.cs", "C.cs"], log.ChangedFiles);

        log.RecordUndone(["C.cs", "B.cs"]);
        Assert.Equal(["A.cs", "B.cs"], log.ChangedFiles);
    }

    [Fact]
    public void RecordUndone_OfAnotherSessionsApply_ChangesNothing()
    {
        var log = new AgentChatLog();
        log.RecordApplied(["A.cs"]);

        log.RecordUndone(["Spec.cs"]);

        Assert.Equal(["A.cs"], log.ChangedFiles);
    }
}
