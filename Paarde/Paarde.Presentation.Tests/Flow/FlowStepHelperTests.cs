using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.Flow;

// Small pure helpers behind the guided flow's Spec and Test steps.
public class FlowStepHelperTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "paarde-flow-" + Guid.NewGuid().ToString("N"));

    public FlowStepHelperTests() => Directory.CreateDirectory(_temp);

    public void Dispose() => Directory.Delete(_temp, recursive: true);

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
