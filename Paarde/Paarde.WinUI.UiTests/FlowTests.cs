using FlaUI.Core.Definitions;

namespace Paarde.WinUI.UiTests;

// specs/sdd-workflow R8.1-R8.3: one shell, flow first. With a saved project folder the app opens
// on a flow step with the nav pane hidden; the Explorer link leaves for the tools, and
// "← Back to <step>" returns. Its own launch, so it sees the app as it starts.
public class FlowTests(PaardeApp app) : IClassFixture<PaardeApp>
{
    [Fact]
    public void Startup_OpensTheFlow_ThenExplorerAndBackToFlowRoundTrip()
    {
        var explorerLink = AppSession.WaitFor(app.FindExplorerLink, "the flow header's Explorer link");
        Assert.Null(app.FindNavItem("History"));
        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertControlsFitTheWindowWidth(app);
        PageChecks.AssertHealthy(app);

        explorerLink.Patterns.Invoke.Pattern.Invoke();

        AppSession.WaitFor(() => app.FindNavItem("History"), "the nav pane after leaving the flow");
        var backButton = AppSession.WaitFor(
            () => app.Window.FindAllDescendants(app.By.ByControlType(ControlType.Button))
                .FirstOrDefault(b => b.Properties.Name.ValueOrDefault?.StartsWith("← Back to ", StringComparison.Ordinal) == true),
            "the \"← Back to <step>\" button");

        backButton.Patterns.Invoke.Pattern.Invoke();

        AppSession.WaitFor(app.FindExplorerLink, "the flow header again after Back to flow");
        AppSession.WaitFor(() => app.FindNavItem("History") == null ? app.Window : null, "the nav pane to hide again");
        PageChecks.AssertHealthy(app);
    }
}
