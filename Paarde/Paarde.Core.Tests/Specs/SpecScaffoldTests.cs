using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

public sealed class SpecScaffoldTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("paarde-scaffold").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("Add a login page", "add-a-login-page")]
    [InlineData("  CSV -> JSON converter, with column picking and more words", "csv-json-converter-with-column")]
    [InlineData("!!!", "new-feature")]
    public void Slug_UsesTheFirstFiveWords(string text, string expected) =>
        Assert.Equal(expected, SpecScaffold.Slug(text));

    [Fact]
    public void NewSpecPath_AvoidsExistingFolders()
    {
        Assert.Equal(Path.Combine(_temp, "specs", "login", "tasks.md"), SpecScaffold.NewSpecPath(_temp, "Login"));

        Directory.CreateDirectory(Path.Combine(_temp, "specs", "login"));

        Assert.Equal(Path.Combine(_temp, "specs", "login-2", "tasks.md"), SpecScaffold.NewSpecPath(_temp, "Login"));
    }

    [Fact]
    public void RequirementsStarter_KeepsTheTemplateWhenThereIsNoDescription()
    {
        Assert.Equal(SpecTemplates.Requirements("x"), SpecScaffold.RequirementsStarter("x", "  "));
        Assert.Contains("Because.", SpecScaffold.RequirementsStarter("x", "Because."));
    }
}
