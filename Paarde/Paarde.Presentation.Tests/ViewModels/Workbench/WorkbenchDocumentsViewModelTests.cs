using Paarde.Core.Flow;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T3 (R6.1, R6.2) and T4's Back/Forward (R1.3.4).
public class WorkbenchDocumentsViewModelTests
{
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FlowCoordinator _coordinator;
    private readonly WorkbenchDocumentsViewModel _documents;

    public WorkbenchDocumentsViewModelTests()
    {
        _workingDirectory.SetCurrent("/repo");
        _coordinator = new FlowCoordinator(_navigation, _workingDirectory, new FakeLocalSettingsService(), new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        _documents = new WorkbenchDocumentsViewModel(_coordinator);
    }

    [Fact]
    public void StepTab_IsPinnedFirst_AndCantBeClosed()
    {
        Assert.Same(_documents.Step, Assert.Single(_documents.Documents));
        Assert.True(_documents.IsStepSelected);

        _documents.CloseCommand.Execute(_documents.Step);

        Assert.Single(_documents.Documents);
    }

    [Fact]
    public void OpeningAToolPageTwice_ReusesItsTab()
    {
        _documents.OpenToolPage(typeof(SettingsViewModel));
        _documents.SelectStep();
        _documents.OpenToolPage(typeof(SettingsViewModel));

        Assert.Equal(2, _documents.Documents.Count);
        Assert.Equal("Settings", _documents.Selected.Title);
        Assert.False(_documents.IsStepSelected);
    }

    [Fact]
    public void ClosingTheSelectedTab_SelectsTheOneBeforeIt()
    {
        _documents.OpenToolPage(typeof(SettingsViewModel));
        _documents.OpenToolPage(typeof(HistoryViewModel));
        var settings = _documents.Documents[1];

        _documents.CloseCommand.Execute(_documents.Selected);
        Assert.Same(settings, _documents.Selected);

        _documents.CloseCommand.Execute(settings);
        Assert.True(_documents.IsStepSelected);
    }

    [Fact]
    public void ClosingAnotherTab_KeepsTheSelection()
    {
        _documents.OpenToolPage(typeof(SettingsViewModel));
        _documents.OpenToolPage(typeof(HistoryViewModel));
        var history = _documents.Selected;

        _documents.CloseCommand.Execute(_documents.Documents[1]);

        Assert.Same(history, _documents.Selected);
    }

    [Fact]
    public void BackAndForward_MoveBetweenTheStepAndATab()
    {
        var history = new NavigationHistoryViewModel(_coordinator, _documents);
        Assert.False(history.CanGoBack);

        _documents.OpenToolPage(typeof(SettingsViewModel));
        Assert.True(history.CanGoBack);

        history.GoBackCommand.Execute(null);
        Assert.True(_documents.IsStepSelected);
        Assert.True(history.CanGoForward);

        history.GoForwardCommand.Execute(null);
        Assert.Equal("Settings", _documents.Selected.Title);
    }

    [Fact]
    public void Back_SkipsAClosedTab()
    {
        var history = new NavigationHistoryViewModel(_coordinator, _documents);
        _documents.OpenToolPage(typeof(SettingsViewModel));
        _documents.OpenToolPage(typeof(HistoryViewModel));
        _documents.CloseCommand.Execute(_documents.Documents[1]);

        history.GoBackCommand.Execute(null);

        Assert.True(_documents.IsStepSelected);
    }

    [Fact]
    public void History_KeepsAtMostFiftyPlaces()
    {
        var history = new NavigationHistoryViewModel(_coordinator, _documents);
        for (var i = 0; i < 60; i++)
        {
            _documents.OpenToolPage(i % 2 == 0 ? typeof(SettingsViewModel) : typeof(HistoryViewModel));
        }

        Assert.Equal(NavigationHistoryViewModel.Capacity, history.Entries.Count);
    }

    [Fact]
    public void StepTab_IsTitledAfterTheCurrentStep() =>
        Assert.Equal(FlowNames.Step(_coordinator.CurrentStep), _documents.Step.Title);
}
