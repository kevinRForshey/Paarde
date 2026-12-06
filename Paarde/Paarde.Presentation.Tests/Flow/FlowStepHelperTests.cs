using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.Flow;

// Small pure helpers behind the guided flow's Spec and Test steps.
public class FlowStepHelperTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "paarde-flow-" + Guid.NewGuid().ToString("N"));

    public FlowStepHelperTests() => Directory.CreateDirectory(_temp);

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("Add a login page", "add-a-login-page")]
    [InlineData("  CSV -> JSON converter, with column picking and more words", "csv-json-converter-with-column")]
    [InlineData("!!!", "new-feature")]
    public void Slug_UsesTheFirstFiveWords(string text, string expected) =>
        Assert.Equal(expected, SpecStepViewModel.Slug(text));

    [Fact]
    public void NewSpecPath_AvoidsExistingFolders()
    {
        Assert.Equal(Path.Combine(_temp, "specs", "login", "tasks.md"), SpecStepViewModel.NewSpecPath(_temp, "Login"));

        Directory.CreateDirectory(Path.Combine(_temp, "specs", "login"));

        Assert.Equal(Path.Combine(_temp, "specs", "login-2", "tasks.md"), SpecStepViewModel.NewSpecPath(_temp, "Login"));
    }

    [Fact]
    public void SuggestedChecks_DetectsADotNetProject()
    {
        File.WriteAllText(Path.Combine(_temp, "App.csproj"), "<Project />");

        var found = SuggestedChecks.Detect(_temp);

        Assert.Contains(found, s => s.BuildCommand == "dotnet build" && s.TestCommand == "dotnet test");
    }

    [Fact]
    public void SuggestedChecks_NothingForAnEmptyOrMissingFolder()
    {
        Assert.Empty(SuggestedChecks.Detect(_temp));
        Assert.Empty(SuggestedChecks.Detect(null));
    }
}
