using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T8 (R3.2, R4.2, R4.5, R6.1, R6.4): the centre tabs in each mode.
public sealed class WorkbenchDocumentsModeTests : IDisposable
{
    private readonly PresentationHost _host = new();

    public void Dispose() => _host.Dispose();

    private WorkbenchDocumentsViewModel Documents => _host.Get<WorkbenchDocumentsViewModel>();

    private IWorkModeService Mode => _host.Get<IWorkModeService>();

    [Fact]
    public void SpecMode_ShowsEveryDocument()
    {
        var documents = Documents;

        Assert.Equal(documents.Documents, documents.VisibleDocuments);
        Assert.Same(documents.Step, documents.Selected);
    }

    // AC-1: Code mode with nothing open shows the start page; the step tab is hidden, not closed.
    [Fact]
    public void CodeMode_HidesTheStepTab_AndShowsTheStartPage()
    {
        var documents = Documents;

        Mode.Set(WorkMode.Code);

        Assert.Contains(documents.Step, documents.Documents);
        Assert.DoesNotContain(documents.Step, documents.VisibleDocuments);
        Assert.Same(documents.CodeStart, Assert.Single(documents.VisibleDocuments));
        Assert.Same(documents.CodeStart, documents.Selected);
    }

    [Fact]
    public void CodeMode_SelectsTheMostRecentOtherTab()
    {
        var folder = _host.MakeProject("a.cs", "b.cs");
        var documents = Documents;
        documents.OpenFile(Path.Combine(folder, "a.cs"));
        documents.OpenFile(Path.Combine(folder, "b.cs"));
        documents.SelectStep();

        Mode.Set(WorkMode.Code);

        Assert.Equal("b.cs", Assert.IsType<FileDocument>(documents.Selected).Tab.FileName);
        Assert.DoesNotContain(documents.CodeStart, documents.VisibleDocuments);
    }

    [Fact]
    public void OpeningAFile_ReplacesTheStartPage_AndClosingItBringsItBack()
    {
        var folder = _host.MakeProject("a.cs");
        var documents = Documents;
        Mode.Set(WorkMode.Code);

        documents.OpenFile(Path.Combine(folder, "a.cs"));
        var file = Assert.IsType<FileDocument>(documents.Selected);
        Assert.DoesNotContain(documents.CodeStart, documents.VisibleDocuments);

        documents.CloseCommand.Execute(file);

        Assert.Same(documents.CodeStart, documents.Selected);
        Assert.Contains(documents.CodeStart, documents.VisibleDocuments);
    }

    // R3.2: back in Spec mode, the step tab is where it was.
    [Fact]
    public void BackToSpec_SelectsTheStepTab()
    {
        var documents = Documents;
        Mode.Set(WorkMode.Code);

        Mode.Set(WorkMode.Spec);

        Assert.Same(documents.Step, documents.Selected);
        Assert.Equal(documents.Documents, documents.VisibleDocuments);
    }

    // The flow moving on its own (a frame navigation) doesn't pull the step tab into Code mode.
    [Fact]
    public void SelectStep_InCodeMode_DoesNothing()
    {
        var documents = Documents;
        Mode.Set(WorkMode.Code);

        documents.SelectStep();

        Assert.Same(documents.CodeStart, documents.Selected);
        Assert.Equal(WorkMode.Code, Mode.Current);
    }

    [Fact]
    public void ShowStep_SwitchesToSpecMode()
    {
        var documents = Documents;
        Mode.Set(WorkMode.Code);

        documents.ShowStep();

        Assert.Equal(WorkMode.Spec, Mode.Current);
        Assert.Same(documents.Step, documents.Selected);
    }

    // R6.4: each switch asks the view to focus the selected document.
    [Fact]
    public void Switching_RequestsFocusOnTheSelectedDocument()
    {
        var documents = Documents;
        var focused = new List<WorkbenchDocument>();
        documents.FocusRequested += (_, d) => focused.Add(d);

        Mode.Set(WorkMode.Code);
        Mode.Set(WorkMode.Spec);

        Assert.Equal([documents.CodeStart, documents.Step], focused);
    }

    // R6.1: a tool page tab stays open across the switch.
    [Fact]
    public void ToolPages_StayOpen()
    {
        var documents = Documents;
        documents.OpenToolPage(typeof(SettingsViewModel));

        Mode.Set(WorkMode.Code);

        Assert.Contains(documents.VisibleDocuments, d => d is ToolPageDocument);
        Assert.IsType<ToolPageDocument>(documents.Selected);
    }
}
