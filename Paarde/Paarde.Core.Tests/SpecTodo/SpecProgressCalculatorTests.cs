using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.SpecTodo;

// specs/spec-working-set T7 (R3.5).
public class SpecProgressCalculatorTests
{
    private const string Example =
        "# Product Spec\n" +
        "\n" +
        "## Epic: Checkout\n" +
        "Some description that is preserved.\n" +
        "\n" +
        "### Feature: Payment\n" +
        "- [x] Task: Integrate gateway\n" +
        "  - [x] Sandbox account\n" +
        "  - [ ] Production keys\n" +
        "- [ ] Bug: Double charge on retry\n" +
        "\n" +
        "### [ ] Feature: Receipts\n";

    [Fact]
    public void CountsEveryOwnCheckboxIncludingHeadings()
    {
        var progress = SpecProgressCalculator.Calculate(Example);

        Assert.Equal(2, progress.Done);
        Assert.Equal(5, progress.Total);
        Assert.Equal(40, progress.Percent);
        Assert.False(progress.IsComplete);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("# Just a heading\n\nSome prose.\n")]
    public void NothingToCountIsZero(string? text)
    {
        var progress = SpecProgressCalculator.Calculate(text);

        Assert.Equal(0, progress.Total);
        Assert.Equal(0, progress.Percent);
        Assert.False(progress.IsComplete);
    }

    [Fact]
    public void AllCheckedIsComplete()
    {
        var progress = SpecProgressCalculator.Calculate("- [x] One\n- [X] Two\n");

        Assert.Equal(new SpecProgress(2, 2), progress);
        Assert.Equal(100, progress.Percent);
        Assert.True(progress.IsComplete);
    }

    [Fact]
    public void TextAndDocumentOverloadsAgreeWithDocumentProgress()
    {
        var doc = SpecParser.Parse(Example);

        Assert.Equal(SpecProgressCalculator.Calculate(Example), SpecProgressCalculator.Calculate(doc));
        Assert.Equal((2, 5), doc.Progress());
    }

    // Every tasks file in this repo has checkable items and sane counts.
    [Fact]
    public void RepositoryTaskFilesHaveSaneCounts()
    {
        var specs = Path.Combine(FindRepoRoot(), "specs");
        var files = Directory.EnumerateFiles(specs, "tasks.md", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var progress = SpecProgressCalculator.Calculate(text);

            Assert.True(progress.Total > 0, $"no checkable items in {file}");
            Assert.InRange(progress.Done, 0, progress.Total);
            Assert.Equal(SpecParser.Parse(text).Progress(), (progress.Done, progress.Total));
        }
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Paarde.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (Paarde.slnx) not found.");
    }
}
