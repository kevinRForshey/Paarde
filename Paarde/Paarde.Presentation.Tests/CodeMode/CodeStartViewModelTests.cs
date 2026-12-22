using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T9 (R2.3, R4.5, R7.2).
public sealed class CodeStartViewModelTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private CodeStartViewModel Start => _host.Get<CodeStartViewModel>();

    [Fact]
    public void RecentFiles_AreTheFilesOpened_NewestFirst()
    {
        var folder = _host.MakeProject("a.cs", "b.cs");
        var start = Start;
        var documents = _host.Get<WorkbenchDocumentsViewModel>();

        documents.OpenFile(Path.Combine(folder, "a.cs"));
        documents.OpenFile(Path.Combine(folder, "b.cs"));
        documents.OpenFile(Path.Combine(folder, "a.cs"));

        Assert.True(start.HasRecentFiles);
        Assert.Equal([Path.Combine(folder, "b.cs"), Path.Combine(folder, "a.cs")], start.RecentFiles.Select(f => f.FullPath));
    }

    [Fact]
    public void RecentFiles_ShowThePathInsideTheProject()
    {
        var folder = _host.MakeProject("src/a.cs");
        _host.Get<IWorkingDirectoryContext>().SetCurrent(folder);
        var start = Start;

        _host.Get<WorkbenchDocumentsViewModel>().OpenFile(Path.Combine(folder, "src", "a.cs"));

        Assert.Equal(Path.Combine("src", "a.cs"), Assert.Single(start.RecentFiles).DisplayPath);
    }

    [Fact]
    public void OpenRecentFile_OpensIt_AndDropsAMissingOne()
    {
        var folder = _host.MakeProject("a.cs");
        var path = Path.Combine(folder, "a.cs");
        var start = Start;
        var documents = _host.Get<WorkbenchDocumentsViewModel>();
        documents.OpenFile(path);
        documents.CloseCommand.Execute(documents.Selected);

        start.OpenRecentFileCommand.Execute(path);
        Assert.Equal(path, Assert.IsType<FileDocument>(documents.Selected).Tab.FilePath);

        File.Delete(path);
        start.OpenRecentFileCommand.Execute(path);
        Assert.Empty(start.RecentFiles);
    }

    [Fact]
    public void GoToFile_OpensQuickOpen()
    {
        Start.GoToFileCommand.Execute(null);

        Assert.True(_host.Get<QuickOpenViewModel>().IsOpen);
    }

    [Fact]
    public void AskAgent_OpensTheAgentWindow_AndAsksForFocus()
    {
        var start = Start;
        var asked = false;
        start.FocusPromptRequested += (_, _) => asked = true;

        start.AskAgentCommand.Execute(null);

        Assert.Equal(ToolWindowCatalog.Assistant, _host.Get<WorkbenchLayoutViewModel>().Right?.Id);
        Assert.True(asked);
    }

    // R2.3: with no project, the page offers a folder.
    [Fact]
    public void HasProject_FollowsTheWorkingDirectory()
    {
        var start = Start;
        Assert.False(start.HasProject);

        _host.Get<IWorkingDirectoryContext>().SetCurrent(_host.MakeProject());

        Assert.True(start.HasProject);
    }

    // R7.2: the intro shows until it's dismissed.
    [Fact]
    public async Task Intro_ShowsUntilDismissed()
    {
        var start = Start;
        Assert.True(start.ShowIntro);
        Assert.False(string.IsNullOrWhiteSpace(CodeStartViewModel.IntroText));

        await start.DismissIntroCommand.ExecuteAsync(null);

        Assert.False(start.ShowIntro);
        Assert.False(new CodeStartViewModel(
            _host.Get<IRecentProjects>(), _host.Get<IWorkModeService>(), _host.Get<IWorkingDirectoryContext>(),
            _host.Get<WorkbenchDocumentsViewModel>(), _host.Get<WorkbenchLayoutViewModel>(),
            _host.Get<QuickOpenViewModel>(), _host.Get<OpenFilesViewModel>()).ShowIntro);
    }
}
