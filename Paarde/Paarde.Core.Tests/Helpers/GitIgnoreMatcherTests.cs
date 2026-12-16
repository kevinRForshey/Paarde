using Paarde.Core.Helpers;

namespace Paarde.Core.Tests.Helpers;

public class GitIgnoreMatcherTests : IDisposable
{
    private readonly string _workingDirectory;

    public GitIgnoreMatcherTests()
    {
        _workingDirectory = Directory.CreateTempSubdirectory("PaardeTests_").FullName;
    }

    public void Dispose()
    {
        if (Directory.Exists(_workingDirectory))
        {
            Directory.Delete(_workingDirectory, recursive: true);
        }
    }

    private void WriteGitIgnore(string content) =>
        File.WriteAllText(Path.Combine(_workingDirectory, ".gitignore"), content);

    [Fact]
    public void IsIgnored_NoGitIgnoreFile_ReturnsFalse()
    {
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "anything.txt"));
    }

    [Fact]
    public void IsIgnored_ExactFileNameMatch_ReturnsTrue()
    {
        WriteGitIgnore("secrets.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "secrets.txt"));
    }

    [Fact]
    public void IsIgnored_NoMatchingPattern_ReturnsFalse()
    {
        WriteGitIgnore("secrets.txt");

        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "other.txt"));
    }

    [Fact]
    public void IsIgnored_CommentsAndBlankLines_AreSkipped()
    {
        WriteGitIgnore("# comment\n\n   \nsecrets.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "secrets.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "# comment"));
    }

    [Fact]
    public void IsIgnored_WildcardExtension_MatchesAnyFileWithThatExtension()
    {
        WriteGitIgnore("*.log");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "output.log"));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "nested/output.log"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "output.txt"));
    }

    [Fact]
    public void IsIgnored_DirectoryPattern_IgnoresEverythingUnderIt()
    {
        WriteGitIgnore("bin/");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "bin/Debug/app.dll"));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/bin/Debug/app.dll"));
    }

    [Fact]
    public void IsIgnored_RootAnchoredPattern_OnlyMatchesAtRoot()
    {
        WriteGitIgnore("/build.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "build.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "nested/build.txt"));
    }

    [Fact]
    public void IsIgnored_DoubleStarWildcard_MatchesAcrossDirectories()
    {
        WriteGitIgnore("logs/**/*.log");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "logs/a/b/output.log"));
    }

    [Fact]
    public void IsIgnored_QuestionMarkWildcard_MatchesSingleCharacter()
    {
        WriteGitIgnore("file?.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "file1.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "file12.txt"));
    }

    [Fact]
    public void IsIgnored_NegationAfterBroaderIgnore_UnIgnoresTheNegatedFile()
    {
        WriteGitIgnore("*.log\n!keep.log");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "output.log"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "keep.log"));
    }

    [Fact]
    public void IsIgnored_LaterPatternOverridesEarlierOne_LastMatchWins()
    {
        WriteGitIgnore("!important.txt\nimportant.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "important.txt"));
    }

    [Fact]
    public void IsIgnored_BackslashPathSeparator_IsNormalizedToForwardSlash()
    {
        WriteGitIgnore("bin/");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "bin\\Debug\\app.dll"));
    }

    [Fact]
    public void IsIgnored_CharacterClass_MatchesAnyOfTheListedCharacters()
    {
        WriteGitIgnore("[Dd]ebug/");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "Debug/app.dll"));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "debug/app.dll"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "Release/app.dll"));
    }

    [Fact]
    public void IsIgnored_CharacterClassRange_MatchesCharactersInTheRange()
    {
        WriteGitIgnore("file[0-9].txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "file1.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "fileA.txt"));
    }

    [Fact]
    public void IsIgnored_BareNegationMarkerWithNothingAfterIt_IsSkippedWithoutMatching()
    {
        // "!" alone becomes an empty pattern once the negation marker is stripped - there's nothing
        // left to match against, so this line should be a no-op rather than negating everything.
        WriteGitIgnore("!\nsecrets.txt");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "secrets.txt"));
    }

    // The parsed rules are cached per .gitignore (a tree build checks every file), so an edit
    // has to be noticed: a change of size, or of write time with the same size.
    [Fact]
    public void IsIgnored_AfterTheGitIgnoreIsEdited_UsesTheNewPatterns()
    {
        WriteGitIgnore("a.txt");
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "a.txt"));

        WriteGitIgnore("bb.txt");
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "a.txt"));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "bb.txt"));

        var path = Path.Combine(_workingDirectory, ".gitignore");
        var written = File.GetLastWriteTimeUtc(path);
        WriteGitIgnore("cc.txt");
        File.SetLastWriteTimeUtc(path, written.AddSeconds(5));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "cc.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "bb.txt"));
    }

    [Fact]
    public void IsIgnored_AfterTheGitIgnoreIsDeleted_IgnoresNothing()
    {
        WriteGitIgnore("a.txt");
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "a.txt"));

        File.Delete(Path.Combine(_workingDirectory, ".gitignore"));

        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "a.txt"));
    }

    // A pattern with no '/' is matched against whole path segments, at any depth.
    [Fact]
    public void IsIgnored_SingleSegmentPattern_MatchesWholeSegmentsOnly()
    {
        WriteGitIgnore("[Bb]in\n*.user");

        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/Bin/app.dll"));
        Assert.True(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/app.csproj.user"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/binary/app.dll"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/cabin.txt"));
        Assert.False(GitIgnoreMatcher.IsIgnored(_workingDirectory, "src/user/readme.md"));
    }

    [Fact]
    public void Load_GivesRulesThatMatchLikeIsIgnored()
    {
        WriteGitIgnore("*.log\n!keep.log");

        var rules = GitIgnoreMatcher.Load(_workingDirectory);

        Assert.True(rules.IsIgnored("logs/a.log"));
        Assert.False(rules.IsIgnored("logs/keep.log"));
        Assert.False(rules.IsIgnored("a.txt"));
    }
}
