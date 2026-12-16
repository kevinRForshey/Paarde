using Paarde.Core.Flow;
using Paarde.Presentation.Services;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Presentation.Tests.ViewModels.Workbench;

// specs/passenger-style-shell T5 (R5.1, R5.2).
public class FlowTreeViewModelTests
{
    private readonly FakeWorkingDirectoryContext _workingDirectory = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeSource _spec = new(FlowStep.Spec);

    private FlowTreeViewModel Create()
    {
        var coordinator = new FlowCoordinator(new FakeNavigationService(), _workingDirectory, new FakeLocalSettingsService(), new FakeUiDispatcher(), new FakeFlowPageAdapterFactory());
        return new FlowTreeViewModel(new FlowRailViewModel(coordinator), _dispatcher, [_spec]);
    }

    private static FlowTreeItem Phase(string key, FlowShape shape = FlowShape.Draft, params FlowTreeItem[] children) =>
        new(key, FlowTreeNodeKind.Phase, key, shape, Children: children);

    private static FlowTreeItem Task(string key) => new(key, FlowTreeNodeKind.Task, key, FlowShape.Unchecked);

    [Fact]
    public void OneNodePerStep_WithTheSameNamesAsTheStepper()
    {
        var sut = Create();

        Assert.Equal(FlowNames.Steps, sut.Nodes.Select(n => n.Title));
    }

    [Fact]
    public void BlockedStep_IsDisabled_AndShowsNoChildren()
    {
        _spec.Items = [Phase("phase:Requirements")];

        var sut = Create();

        var spec = sut.Nodes.Single(n => n.Key == "step:Spec");
        Assert.False(spec.IsEnabled);
        Assert.Equal(FlowShape.Blocked, spec.Shape);
        Assert.Empty(spec.Children);
    }

    [Fact]
    public void Changes_AreCoalescedIntoOneRebuild()
    {
        _workingDirectory.SetCurrent("/repo");
        var sut = Create();
        var before = sut.RebuildCount;

        _spec.Items = [Phase("phase:Requirements")];
        _spec.RaiseChanged();
        _spec.RaiseChanged();
        _spec.RaiseChanged();
        Assert.Equal(1, _dispatcher.PendingCount);

        _dispatcher.RunPending();

        Assert.Equal(before + 1, sut.RebuildCount);
        Assert.Equal("phase:Requirements", Assert.Single(sut.Nodes.Single(n => n.Key == "step:Spec").Children).Key);
    }

    [Fact]
    public void Rebuild_KeepsNodesAndWhatTheUserCollapsed()
    {
        _workingDirectory.SetCurrent("/repo");
        _spec.Items = [Phase("phase:Tasks", FlowShape.Draft, Task("task:1"))];
        var sut = Create();
        var phase = sut.Nodes.Single(n => n.Key == "step:Spec").Children.Single();
        Assert.True(phase.IsExpanded);

        phase.IsExpanded = false;
        _spec.Items = [Phase("phase:Tasks", FlowShape.Draft, Task("task:1"), Task("task:2"))];
        sut.Rebuild();

        var after = sut.Nodes.Single(n => n.Key == "step:Spec").Children.Single();
        Assert.Same(phase, after);
        Assert.False(after.IsExpanded);
        Assert.Equal(2, after.Children.Count);
    }

    [Fact]
    public void ApprovedPhases_StartCollapsed()
    {
        _workingDirectory.SetCurrent("/repo");
        _spec.Items = [Phase("phase:Requirements", FlowShape.Approved, Task("x"))];

        var sut = Create();

        Assert.False(sut.Nodes.Single(n => n.Key == "step:Spec").Children.Single().IsExpanded);
    }

    // R5.2.2: the spec's name is a row of its own, open even once every phase under it is approved.
    [Fact]
    public void SpecRow_StartsExpanded_WithItsPhasesUnderIt()
    {
        _workingDirectory.SetCurrent("/repo");
        _spec.Items = [new("spec:csv-export", FlowTreeNodeKind.Spec, "csv-export", FlowShape.Approved,
            Children: [Phase("phase:Requirements", FlowShape.Approved, Task("x"))])];

        var sut = Create();

        var spec = sut.Nodes.Single(n => n.Key == "step:Spec").Children.Single();
        Assert.Equal("csv-export", spec.Title);
        Assert.True(spec.IsExpanded);
        Assert.False(spec.Children.Single().IsExpanded);
    }

    private sealed class FakeSource(FlowStep step) : IFlowTreeSource
    {
        public FlowStep Step { get; } = step;

        public IReadOnlyList<FlowTreeItem> Items { get; set; } = [];

        public event EventHandler? Changed;

        public IReadOnlyList<FlowTreeItem> GetChildren() => Items;

        public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
    }
}
