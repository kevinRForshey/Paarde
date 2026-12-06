using Paarde.Core.Models;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests.ViewModels;

public class RunConfigurationRowViewModelTests
{
    private static readonly RunConfiguration Detected =
        new("id-1", "App", "csharp", "/repo", "src/App/App.csproj", "dotnet build", "dotnet run", IsAutoDetected: true);

    [Fact]
    public void RoundTripsTheConfiguration()
    {
        var row = new RunConfigurationRowViewModel(Detected, _ => { }, _ => { });

        Assert.Equal(Detected, row.ToConfiguration());
        Assert.True(row.IsAutoDetected);
    }

    [Fact]
    public void EveryEdit_NotifiesAndClearsTheAutoBadgeOnce()
    {
        var changes = 0;
        var badgeChanges = 0;
        var row = new RunConfigurationRowViewModel(Detected, _ => changes++, _ => { });
        row.PropertyChanged += (_, e) => badgeChanges += e.PropertyName == nameof(RunConfigurationRowViewModel.IsAutoDetected) ? 1 : 0;

        row.Name = "Web";
        row.LanguageId = "typescript";
        row.WorkingDirectoryPath = "/web";
        row.ProjectRelativePath = "package.json";
        row.BuildCommand = "npm run build";
        row.RunCommand = "npm start";

        Assert.Equal(6, changes);
        Assert.Equal(1, badgeChanges);
        Assert.False(row.IsAutoDetected);
        Assert.Equal(
            new RunConfiguration("id-1", "Web", "typescript", "/web", "package.json", "npm run build", "npm start", false),
            row.ToConfiguration());
    }

    [Fact]
    public void Delete_AsksTheOwner()
    {
        RunConfigurationRowViewModel? deleted = null;
        var row = new RunConfigurationRowViewModel(Detected, _ => { }, r => deleted = r);

        row.DeleteCommand.Execute(null);

        Assert.Same(row, deleted);
    }
}
