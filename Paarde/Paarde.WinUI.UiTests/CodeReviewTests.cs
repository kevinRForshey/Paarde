using System.Text.Json;

using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Paarde.WinUI.UiTests;

// specs/enforced-code-review W4 (AC-2): with code review Required, the Build step's Apply stays
// disabled until each changed file is ticked as reviewed.
public class CodeReviewTests(RequiredReviewApp app) : IClassFixture<RequiredReviewApp>
{
    [Fact]
    public void RequiredMode_BlocksApplyUntilEachFileIsTicked()
    {
        var buildStep = AppSession.WaitFor(() => FindRailStep("Build"), "the flow rail's Build step");
        buildStep.Patterns.Invoke.Pattern.Invoke();

        var primary = AppSession.WaitFor(FindPrimary, "the flow footer's primary button");
        if (!primary.IsEnabled)
        {
            // Nothing to build from the spec, so the request box is open: type one.
            var request = AppSession.WaitFor(
                () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Edit).And(app.By.ByName("Request"))),
                "the Build step's request box");
            request.Patterns.Value.Pattern.SetValue("Add a Hello method to Greeter.");
        }

        primary = AppSession.WaitFor(() => FindPrimary() is { IsEnabled: true } p && Name(p) == "Run agent" ? p : null,
            () => $"\"Run agent\" to be enabled (the footer says \"{Name(FindPrimary())}\")");
        primary.Patterns.Invoke.Pattern.Invoke();

        // The fake CLI answers with one changed file; Apply is there but closed.
        primary = AppSession.WaitFor(() => FindPrimary() is { } p && Name(p).StartsWith("Apply 1 change", StringComparison.Ordinal) ? p : null,
            () => $"the footer to offer \"Apply 1 change\" (it says \"{Name(FindPrimary())}\")",
            TimeSpan.FromSeconds(60));
        Assert.False(primary.IsEnabled, "Apply should stay disabled until the file is reviewed.");

        var row = AppSession.WaitFor(
            () => FindReviewList()?.FindFirstDescendant(app.By.ByControlType(ControlType.ListItem)),
            "the Sample.cs row in the code review list");
        row.Patterns.SelectionItem.Pattern.Select();

        var checkBox = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.CheckBox).And(app.By.ByName("I have reviewed Sample.cs"))),
            "the \"I've reviewed this file\" checkbox for Sample.cs");
        Assert.Equal(ToggleState.Off, checkBox.Patterns.Toggle.Pattern.ToggleState.Value);
        Assert.False(FindPrimary()!.IsEnabled, "Apply should still be disabled before the tick.");

        // Selecting the row shows the file's step cards beside the review: the flow never opens
        // Explorer, so this is TutorialViewModel.Selected's file-list fallback (T22 follow-up).
        // The step's own Apply sits behind the same gate as the footer's.
        var stepApply = AppSession.WaitFor(FindStepApply, "the \"Apply this change\" button on Sample.cs's step card");
        Assert.False(stepApply.IsEnabled, "The step's Apply should be disabled until the file is reviewed.");

        checkBox.Patterns.Toggle.Pattern.Toggle();

        AppSession.WaitFor(() => FindPrimary() is { IsEnabled: true } p ? p : null, "Apply to be enabled once the file is ticked");
        AppSession.WaitFor(() => FindStepApply() is { IsEnabled: true } b ? b : null, "the step's Apply to be enabled once the file is ticked");

        // Unticking closes the gate again, and nothing was written while it was closed.
        checkBox.Patterns.Toggle.Pattern.Toggle();
        AppSession.WaitFor(() => FindPrimary() is { IsEnabled: false } p ? p : null, "Apply to be disabled again after unticking");
        AppSession.WaitFor(() => FindStepApply() is { IsEnabled: false } b ? b : null, "the step's Apply to be disabled again after unticking");
        Assert.Equal(RequiredReviewApp.OriginalSample, File.ReadAllText(Path.Combine(app.ProjectFolder, "Sample.cs")));

        PageChecks.AssertHealthy(app);
    }

    private AutomationElement? FindPrimary() =>
        app.Window.FindFirstDescendant(app.By.ByAutomationId("FlowPrimaryButton"));

    private AutomationElement? FindStepApply() =>
        app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Button).And(app.By.ByName("Apply this change")));

    private AutomationElement? FindReviewList() =>
        app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.List).And(app.By.ByName("Files to review")));

    // A rail step's name is its tooltip: "Go to Build", "Build: you are here", ...
    private AutomationElement? FindRailStep(string title) =>
        app.Window.FindAllDescendants(app.By.ByControlType(ControlType.Button))
            .FirstOrDefault(b => Name(b) is var n && (n == $"Go to {title}" || n.StartsWith($"{title}: ", StringComparison.Ordinal)));

    private static string Name(AutomationElement? element) => element?.Properties.Name.ValueOrDefault ?? string.Empty;
}

// specs/enforced-code-review W1 (R1.1): Settings shows the saved mode, and the section's controls
// have names. Its own launch, so it doesn't leave the flow under CodeReviewTests.
public class CodeReviewSettingsTests(RequiredReviewApp app) : IClassFixture<RequiredReviewApp>
{
    [Fact]
    public void Settings_ShowsTheSavedReviewMode()
    {
        app.NavigateTo("Settings");

        var required = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.RadioButton).And(app.By.ByName("Code review: Required"))),
            "the \"Code review: Required\" option");
        Assert.True(required.Patterns.SelectionItem.Pattern.IsSelected.Value, "Required should be the selected mode.");

        foreach (var other in new[] { "Code review: Off", "Code review: Super strict" })
        {
            var option = app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.RadioButton).And(app.By.ByName(other)));
            Assert.NotNull(option);
            Assert.False(option.Patterns.SelectionItem.Pattern.IsSelected.Value, $"{other} shouldn't be selected.");
        }

        Assert.NotNull(app.Window.FindFirstDescendant(app.By.ByName("Large change: files")));
        Assert.NotNull(app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Button).And(app.By.ByName("Create project policy from my settings"))));
        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);
    }
}

// The app with code review Required and a fake `claude` that ignores the prompt and replies with
// one changed file, so the Build step reaches its review without a real CLI or network.
public sealed class RequiredReviewApp() : AppSession(Configure)
{
    public const string OriginalSample = "namespace Sample;\n\npublic class Greeter\n{\n}\n";

    private const string ChangedSample = "namespace Sample;\n\npublic class Greeter\n{\n    public string Hello() => \"Hello\";\n}\n";

    private static void Configure(AppSession session, Dictionary<string, string> settings)
    {
        var reply = JsonSerializer.Serialize(new
        {
            responseType = "development",
            tutorial = "Adds a Hello method to Greeter.",
            files = new[]
            {
                new
                {
                    path = "Sample.cs",
                    content = ChangedSample,
                    steps = new[] { new { title = "Add Hello", explanation = "Returns a greeting.", snippet = "public string Hello() => \"Hello\";" } },
                },
            },
        });
        var lines = new[]
        {
            JsonSerializer.Serialize(new
            {
                type = "stream_event",
                @event = new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = reply } },
            }),
            JsonSerializer.Serialize(new { type = "result", session_id = "ui-test", duration_ms = 1 }),
        };
        var replyPath = Path.Combine(session.DataFolder, "fake-claude-reply.ndjson");
        File.WriteAllLines(replyPath, lines);

        // Reads the prompt to the end first: ClaudeCliRunner writes it to stdin, and exiting
        // before then would break the pipe under it.
        var cliPath = Path.Combine(session.DataFolder, "fake-claude.cmd");
        File.WriteAllText(cliPath, "@echo off\r\nfindstr \"^\" >nul\r\ntype \"%~dp0fake-claude-reply.ndjson\"\r\n");

        settings["ClaudeCliExecutablePath"] = SettingValue(cliPath);
        settings["CodeReviewMode"] = SettingValue("required");
    }
}
