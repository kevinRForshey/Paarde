using Paarde.Presentation.ViewModels.Planning;

namespace Paarde.Presentation.Tests.ViewModels.Planning;

// specs/ease-of-use T16 (R2.3, design §2).
public class PlanningSuggesterTests
{
    private static string Words(int count) => string.Join(' ', Enumerable.Repeat("word", count));

    [Theory]
    [InlineData("Fix the crash when the input file is empty")]
    [InlineData("rename the --out flag to --output")]
    [InlineData("There's a typo in the README")]
    [InlineData("Bump the Avalonia version to 11.3.22")]
    [InlineData("Update the copyright year")]
    [InlineData("Change the button text on the Save step to Commit")]
    public void ShortFixes_AreJustDoIt(string description) =>
        Assert.Equal(PlanningLevel.JustDoIt, PlanningSuggester.Suggest(description, justDoItAvailable: true));

    [Fact]
    public void ShortFixes_AreATaskList_WhenJustDoItIsUnavailable() =>
        Assert.Equal(PlanningLevel.TaskList, PlanningSuggester.Suggest("Fix the crash on empty input", justDoItAvailable: false));

    [Fact]
    public void AFixVerb_InALongDescription_IsNotJustDoIt() =>
        Assert.Equal(PlanningLevel.TaskList, PlanningSuggester.Suggest("Fix " + Words(PlanningSuggester.JustDoItMaxWords), justDoItAvailable: true));

    [Theory]
    [InlineData("Add a --verbose flag that prints each file")]
    [InlineData("Add a prefix option, with fixtures and suffixes")]
    public void ShortChangesWithoutAFixVerb_AreATaskList(string description) =>
        Assert.Equal(PlanningLevel.TaskList, PlanningSuggester.Suggest(description, justDoItAvailable: true));

    [Fact]
    public void UpToSixtyWords_IsATaskList_AndMoreIsAFullSpec()
    {
        Assert.Equal(PlanningLevel.TaskList, PlanningSuggester.Suggest(Words(PlanningSuggester.TaskListMaxWords), true));
        Assert.Equal(PlanningLevel.FullSpec, PlanningSuggester.Suggest(Words(PlanningSuggester.TaskListMaxWords + 1), true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingTyped_IsAFullSpec(string? description) =>
        Assert.Equal(PlanningLevel.FullSpec, PlanningSuggester.Suggest(description, true));
}
