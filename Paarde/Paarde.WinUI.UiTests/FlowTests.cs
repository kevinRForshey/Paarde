using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Paarde.WinUI.UiTests;

// specs/passenger-style-shell T24 (R1, R5, R6): the workbench opens on the step tab with the
// stepper in the toolbar; the Flow tool window lists the steps; a tool page opens as its own tab
// and the step tab is one click away. Its own launch, so it sees the app as it starts.
public class FlowTests(PaardeApp app) : IClassFixture<PaardeApp>
{
    [Fact]
    public void Startup_OpensTheStepTab_FlowTreeAndSettingsTabRoundTrip()
    {
        // R6.1: the step tab is the first tab and starts selected.
        var stepTab = AppSession.WaitFor(FirstTab, "the step tab");
        Assert.True(stepTab.Patterns.SelectionItem.Pattern.IsSelected.Value, "The step tab should start selected.");
        var stepTitle = stepTab.Properties.Name.Value;

        // R1.4: the stepper marks the current step ("<step>: you are here").
        AppSession.WaitFor(
            () => app.Window.FindAllDescendants(app.By.ByControlType(ControlType.Button))
                .FirstOrDefault(b => b.Properties.Name.ValueOrDefault?.EndsWith(": you are here", StringComparison.Ordinal) == true),
            "the toolbar stepper's current step");
        Assert.NotNull(app.FindButton("Search"));
        Assert.NotNull(app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.ComboBox).And(app.By.ByName("Run configuration"))));
        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);

        // R5: the Flow tool window's tree lists the steps.
        app.OpenToolWindow("Flow");
        var flowTree = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Tree).And(app.By.ByName("Flow"))),
            "the Flow tool window's tree");
        AppSession.WaitFor(
            () => flowTree.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Length >= 5 ? flowTree : null,
            () => "the five steps in the Flow tree; it has: "
                + string.Join(", ", flowTree.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Select(i => $"\"{i.Properties.Name.ValueOrDefault}\"")));
        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);

        // R6.2: Settings opens as a tab beside the step tab; the step tab brings the flow back.
        app.NavigateTo("Settings");
        stepTab = AppSession.WaitFor(FirstTab, "the step tab");
        Assert.False(stepTab.Patterns.SelectionItem.Pattern.IsSelected.Value, "Settings should be the selected tab.");

        stepTab.Patterns.SelectionItem.Pattern.Select();

        AppSession.WaitFor(
            () => FirstTab() is { } tab && tab.Patterns.SelectionItem.Pattern.IsSelected.Value ? tab : null,
            $"the \"{stepTitle}\" step tab to be selected again");
        Assert.NotNull(app.FindTab("Settings"));
        PageChecks.AssertHealthy(app);
    }

    // The step tab is always the first tab (R6.1), and the split group is shut.
    private AutomationElement? FirstTab() =>
        app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.TabItem));
}
