using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T4 (R1.3.1): the project badge.
public class MainToolbarViewModelTests
{
    [Theory]
    [InlineData("todo-cli", "TC")]
    [InlineData("Paarde", "PA")]
    [InlineData("my_app", "MA")]
    [InlineData("myProject", "MP")]
    [InlineData("x", "X")]
    [InlineData("---", "?")]
    public void Initials_TakeTwoLetters(string folder, string expected) =>
        Assert.Equal(expected, MainToolbarViewModel.Initials(folder));

    [Fact]
    public void Fnv1a_MatchesTheReferenceValues()
    {
        Assert.Equal(0x811C9DC5u, MainToolbarViewModel.Fnv1a32(string.Empty));
        Assert.Equal(0xE40C292Cu, MainToolbarViewModel.Fnv1a32("a"));
    }

    [Fact]
    public void BadgeColour_DoesntDependOnSeparatorsOrCase() =>
        Assert.Equal(
            MainToolbarViewModel.Fnv1a32(MainToolbarViewModel.NormalizePath(@"C:\Src\Todo-Cli\")),
            MainToolbarViewModel.Fnv1a32(MainToolbarViewModel.NormalizePath("c:/src/todo-cli")));

    [Theory]
    [InlineData("/home/me/todo-cli/", "todo-cli")]
    [InlineData(@"C:\src\Paarde", "Paarde")]
    public void FolderName_IgnoresTrailingSlashes(string path, string expected) =>
        Assert.Equal(expected, MainToolbarViewModel.FolderName(path));
}
