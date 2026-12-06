using System.Text;
using Paarde.Core.Flow;

namespace Paarde.Core.Tests.Flow;

public class FailureExcerptTests
{
    [Fact]
    public void Build_EmptyOutput_ReturnsEmpty() => Assert.Equal(string.Empty, FailureExcerpt.Build(null, ""));

    [Fact]
    public void Build_KeepsEarlyErrorLinesAndTheTail()
    {
        var lines = Enumerable.Range(0, 200).Select(i => $"line {i}").ToList();
        lines[5] = "Foo.cs(3,1): error CS1002: ; expected";

        var excerpt = FailureExcerpt.Build(string.Join('\n', lines), null).Split('\n');

        Assert.Equal("Foo.cs(3,1): error CS1002: ; expected", excerpt[0]);
        Assert.Equal("line 199", excerpt[^1]);
        Assert.Equal(1 + FailureExcerpt.TailLineCount, excerpt.Length);
        Assert.DoesNotContain("line 6", excerpt);
    }

    [Fact]
    public void Build_DeduplicatesRepeatedLines()
    {
        var excerpt = FailureExcerpt.Build("error X\nerror X\nerror X", "error X");

        Assert.Equal("error X", excerpt);
    }

    [Fact]
    public void Build_CapsAt8KbKeepingTheEnd()
    {
        var lines = Enumerable.Range(0, 500).Select(i => $"error {i} " + new string('x', 100));

        var excerpt = FailureExcerpt.Build(string.Join('\n', lines), null);

        Assert.True(Encoding.UTF8.GetByteCount(excerpt) <= FailureExcerpt.MaxBytes);
        Assert.EndsWith("error 499 " + new string('x', 100), excerpt);
    }
}
