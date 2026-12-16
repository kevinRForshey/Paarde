using Paarde.Core.Services;

namespace Paarde.Core.Tests.Services;

// specs/ease-of-use T18 (R5.4): moved unchanged from the Presentation tests of
// SuggestedChecks.Detect, then pointed at RunConfigurationDetector.DetectChecks.
public class RunConfigurationDetectorChecksTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("PaardeChecks_").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("App.slnx", ".NET")]
    [InlineData("package.json", "Node")]
    [InlineData("Cargo.toml", "Rust")]
    [InlineData("go.mod", "Go")]
    [InlineData("requirements.txt", "Python")]
    [InlineData("pom.xml", "Maven")]
    [InlineData("build.gradle.kts", "Gradle")]
    public void RecognisesTheProject(string marker, string label)
    {
        File.WriteAllText(Path.Combine(_temp, marker), string.Empty);

        var found = RunConfigurationDetector.DetectChecks(_temp);

        Assert.Equal(label, Assert.Single(found).Label);
        Assert.Contains(found[0].TestCommand, found[0].Display);
    }

    [Fact]
    public void DetectsADotNetProject()
    {
        File.WriteAllText(Path.Combine(_temp, "App.csproj"), "<Project />");

        var found = RunConfigurationDetector.DetectChecks(_temp);

        Assert.Contains(found, s => s.BuildCommand == "dotnet build" && s.TestCommand == "dotnet test");
    }

    [Fact]
    public void DetectsADotNetProjectTwoLevelsDown()
    {
        Directory.CreateDirectory(Path.Combine(_temp, "src", "App"));
        File.WriteAllText(Path.Combine(_temp, "src", "App", "App.csproj"), "<Project />");

        Assert.Equal(".NET", Assert.Single(RunConfigurationDetector.DetectChecks(_temp)).Label);
    }

    [Fact]
    public void NothingForAnEmptyOrMissingFolder()
    {
        Assert.Empty(RunConfigurationDetector.DetectChecks(_temp));
        Assert.Empty(RunConfigurationDetector.DetectChecks(null));
        Assert.Empty(RunConfigurationDetector.DetectChecks("/no/such/folder/here"));
    }
}
