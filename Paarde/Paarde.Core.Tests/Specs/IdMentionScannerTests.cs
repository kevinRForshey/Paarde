using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T14 (R2.3, R2.4, AC-5).
public class IdMentionScannerTests
{
    private static readonly IReadOnlySet<string> Ids =
        new HashSet<string> { "R1", "R1.2", "R1.2.3", "R10", "NFR-2", "AC-5", "T3" };

    private static List<string> Found(string path, string text) =>
        IdMentionScanner.Scan(path, text, Ids, "my-feature").Select(m => $"{m.Id}@{m.Line}").ToList();

    [Theory]
    [InlineData("// covers R1", "R1@1")]
    [InlineData("// covers R1.2", "R1.2@1")]
    [InlineData("// covers R1.2.3", "R1.2.3@1")]
    [InlineData("// see R10", "R10@1")]
    [InlineData("// GR1 and R1x and R1-a", "")]
    [InlineData("// version 2.R1 here", "")]
    [InlineData("// NFR-2 and AC-5", "NFR-2@1,AC-5@1")]
    [InlineData("// NFR-20 and AC-55", "")]
    [InlineData("// T3 done", "T3@1")]
    [InlineData("// R1.9 is not ours", "")]
    [InlineData("// end R1.", "R1@1")]
    public void MatchesWholeIdsInComments(string text, string expected) =>
        Assert.Equal(expected, string.Join(",", Found("src/Foo.cs", text)));

    [Fact]
    public void BareIdsInCodeDoNotCount()
    {
        var text = "var R1 = 2;\nvar x = \"R1.2\"; // R10\n/* R1\n   NFR-2 */ int T3;";
        Assert.Equal(["R1.2@2", "R10@2", "R1@3", "NFR-2@4"], Found("src/Foo.cs", text));
    }

    [Fact]
    public void QualifiedMentionsCountAnywhereAndOtherSpecsAreSkipped()
    {
        var text = "[Spec(specs/my-feature, R1)] x\nint y; // specs/other-feature R1.2\nR10 specs/my-feature";
        Assert.Equal(["R1@1", "R10@3"], Found("src/Foo.cs", text));
    }

    [Fact]
    public void EachIdIsReportedOncePerLine() =>
        Assert.Equal(["R1@1", "R1@2"], Found("a.cs", "// R1 and R1 again\n// R1"));

    [Theory]
    [InlineData("a.py", "x = 1  # R1", "R1@1")]
    [InlineData("a.py", "R1 = 'R10'", "R10@1")]
    [InlineData("a.py", "s = \"\"\"\nR1\n\"\"\"", "R1@2")]
    [InlineData("a.sql", "select R1 -- R10", "R10@1")]
    [InlineData("a.axaml", "<R1 /><!-- R10 -->", "R10@1")]
    [InlineData("a.ts", "const s = `\nR1\n`; R10", "R1@2")]
    [InlineData("a.cs", "var s = @\"a\"\"\nR1\"; R10", "R1@2")]
    [InlineData("a.cs", "var s = \"a\\\"R1\"; R10", "R1@1")]
    [InlineData("README.md", "Covers R1 and R10.", "R1@1,R10@1")]
    [InlineData("notes", "R1", "R1@1")]
    public void LexesCommentsAndStringsByExtension(string path, string text, string expected) =>
        Assert.Equal(expected, string.Join(",", Found(path, text)));

    [Fact]
    public void UnderscoreAliasNamesTheDottedIdInTestFilesOnly() // AC-5
    {
        var test = "public void R1_2_RejectsEmptyInput() { }\npublic void R1_2_3() { }\nvoid R1_Works() {}\nvoid XR1_2() {}";
        Assert.Equal(["R1.2@1", "R1.2.3@2", "R1@3"], Found("Paarde.Core.Tests/Specs/FooTests.cs", test));
        Assert.Empty(Found("src/Foo.cs", "public void R1_2_RejectsEmptyInput() { }"));
    }

    [Fact]
    public void AStringR10DoesNotCountForR1() // AC-5
    {
        var mentions = IdMentionScanner.Scan("tests/x_test.go", "s := \"R10\"", Ids, "my-feature").ToList();
        Assert.Equal("R10", Assert.Single(mentions).Id);
        Assert.True(mentions[0].IsTest);
    }

    [Fact]
    public void PathsUseForwardSlashes() =>
        Assert.Equal("src/a/Foo.cs", Assert.Single(IdMentionScanner.Scan(@"src\a\Foo.cs", "// R1", Ids, "f")).Path);

    [Fact]
    public void NoIdsFindsNothing() =>
        Assert.Empty(IdMentionScanner.Scan("a.md", "R1", new HashSet<string>(), "f"));

    [Theory]
    [InlineData("Paarde.Core.Tests/Specs/Foo.cs", true)]
    [InlineData("src/Foo.Test/Bar.cs", true)]
    [InlineData("test/foo.go", true)]
    [InlineData("pkg/tests/helpers.py", true)]
    [InlineData("web/__tests__/a.js", true)]
    [InlineData("src/FooTests.cs", true)]
    [InlineData("src/FooTest.java", true)]
    [InlineData("web/a.test.ts", true)]
    [InlineData("web/a.spec.js", true)]
    [InlineData("pkg/a_test.go", true)]
    [InlineData("pkg/test_a.py", true)]
    [InlineData(@"Foo.Tests\A.cs", true)]
    [InlineData("src/Foo.cs", false)]
    [InlineData("src/Testing/Foo.cs", false)]
    [InlineData("src/Contest.cs", false)]
    [InlineData("specs/a/tasks.md", false)]
    [InlineData("", false)]
    public void RecognisesTestPaths(string path, bool expected) =>
        Assert.Equal(expected, IdMentionScanner.IsTestPath(path));
}
