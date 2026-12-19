using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public sealed class MentionFileIndexTests : IDisposable
{
    private readonly MentionFileIndex _sut = new();
    private readonly string _root = Directory.CreateTempSubdirectory("paarde-mention-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankWorkingDirectory_HasNoMatches(string workingDirectory)
    {
        Assert.Empty(_sut.FindMatches(workingDirectory, "a"));
    }

    [Fact]
    public void AMissingWorkingDirectory_HasNoMatches()
    {
        Assert.Empty(_sut.FindMatches(Path.Combine(_root, "missing"), "a"));
    }

    [Fact]
    public void Matches_AreRelativePathsContainingTheQuery()
    {
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        File.WriteAllText(Path.Combine(_root, "src", "Alpha.cs"), "");
        File.WriteAllText(Path.Combine(_root, "Beta.cs"), "");

        Assert.Equal(["src/Alpha.cs"], _sut.FindMatches(_root, "alpha"));
    }

    [Fact]
    public void TheTree_IsCachedUntilInvalidated()
    {
        File.WriteAllText(Path.Combine(_root, "First.cs"), "");
        Assert.Equal(["First.cs"], _sut.FindMatches(_root, ".cs"));

        File.WriteAllText(Path.Combine(_root, "Second.cs"), "");
        Assert.Equal(["First.cs"], _sut.FindMatches(_root, ".cs"));

        _sut.Invalidate();
        Assert.Equal(["First.cs", "Second.cs"], _sut.FindMatches(_root, ".cs"));
    }

    [Fact]
    public void ADifferentWorkingDirectory_IsWalkedAfresh()
    {
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        File.WriteAllText(Path.Combine(_root, "Root.cs"), "");
        File.WriteAllText(Path.Combine(other, "Other.cs"), "");

        Assert.Contains("Root.cs", _sut.FindMatches(_root, ".cs"));
        Assert.Equal(["Other.cs"], _sut.FindMatches(other, ".cs"));
    }
}
