using System.Text;

using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace Paarde.WinUI.UiTests;

// The tools pages, reached from the flow through the Explorer link (AppSession.OpenTools).
public class ToolPagesTests(PaardeApp app) : IClassFixture<PaardeApp>
{
    [Fact]
    public void MainWindow_IsTitledPaarde()
    {
        Assert.Equal("Paarde", app.Window.Title);
        PageChecks.AssertHealthy(app);
    }

    [Theory]
    [InlineData("Explorer")]
    [InlineData("ToDo")]
    [InlineData("Terminal")]
    [InlineData("History")]
    [InlineData("Settings")]
    public void Page_Opens_WithNamedControlsThatFitTheWindow(string pageName)
    {
        app.NavigateTo(pageName);

        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertControlsFitTheWindowWidth(app);
        PageChecks.AssertHealthy(app);
    }

    [Fact]
    public void Explorer_ListsTheWorkingDirectory_AndOpensAFileInATab()
    {
        app.NavigateTo("Explorer");

        var file = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("Sample.cs"))),
            "Sample.cs in the file tree");
        Assert.NotNull(app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("notes.md"))));

        app.BringToFront();
        file.Click();

        AppSession.WaitFor(
            () => app.Window.FindAllDescendants(app.By.ByControlType(ControlType.TabItem))
                .FirstOrDefault(tab => tab.Properties.Name.ValueOrDefault?.Contains("Sample.cs") == true),
            () => "a Sample.cs editor tab; tabs: "
                + string.Join(", ", app.Window.FindAllDescendants(app.By.ByControlType(ControlType.TabItem)).Select(tab => $"\"{tab.Properties.Name.ValueOrDefault}\"")));
        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);
    }

    // specs/spec-todo T20 / AC-7: check an item, save, and the file changes on that line only.
    [Fact]
    public void SpecTodo_CheckingAnItemAndSaving_RewritesOnlyThatLine()
    {
        app.NavigateTo("ToDo");

        // Tests share the app and may run in any order, so pick TODO.md rather than assume it's open.
        AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByAutomationId("SpecFilesTree"))
                ?.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("TODO.md")))?.AsTreeItem(),
            "TODO.md in the Spec files tree").Select();

        var item = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("First task"))),
            () => "\"First task\" in the ToDo tree; tree items: "
                + string.Join(", ", app.Window.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Select(i => $"\"{i.Properties.Name.ValueOrDefault}\"")));
        var checkBox = AppSession.WaitFor(
            () => item.FindFirstDescendant(app.By.ByControlType(ControlType.CheckBox))?.AsCheckBox(),
            "the \"First task\" row's check box");
        var saveButton = app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Button).And(app.By.ByName("Save")))?.AsButton();
        Assert.NotNull(saveButton);
        Assert.False(saveButton.IsEnabled, "Save is enabled before anything changed.");
        Assert.Equal(ToggleState.Off, checkBox.ToggleState);

        checkBox.Toggle();

        AppSession.WaitFor(() => checkBox.ToggleState == ToggleState.On ? checkBox : null, "the \"First task\" check box to show checked");
        AppSession.WaitFor(
            () => saveButton.IsEnabled ? saveButton : null,
            () => "Save to be enabled by the pending change; Auto-save is "
                + (app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.CheckBox).And(app.By.ByName("Auto-save")))?.AsCheckBox().ToggleState.ToString() ?? "missing")
                + $", and TODO.md holds:\n{File.ReadAllText(app.SpecPath)}");
        Assert.Equal(AppSession.SpecText, File.ReadAllText(app.SpecPath)); // Not written until Save.

        saveButton.Invoke();

        var expected = AppSession.SpecText.Replace("- [ ] First task", "- [x] First task", StringComparison.Ordinal);
        AppSession.WaitFor(
            () => File.ReadAllBytes(app.SpecPath).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(expected)) ? saveButton : null,
            () => $"TODO.md to hold the checked item, with nothing else changed; it holds:\n{File.ReadAllText(app.SpecPath)}");
        AppSession.WaitFor(() => saveButton.IsEnabled ? null : saveButton, "Save to be disabled once nothing is pending");

        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);
    }

    // specs/spec-todo T30 / AC-8, AC-9: the file tree lists the project's Markdown files, picking
    // one opens its checklist, and the document pane shows the open file.
    [Fact]
    public void SpecTodo_FileTreeOpensAnotherSpecAndTheDocumentPaneShowsIt()
    {
        app.NavigateTo("ToDo");

        var filesTree = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByAutomationId("SpecFilesTree")),
            "the Spec files tree");
        AppSession.WaitFor(
            () => filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("TODO.md"))),
            "TODO.md in the Spec files tree");
        AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByName("Spec document")),
            "the Spec document pane");

        var notes = AppSession.WaitFor(
            () => filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("notes.md")))?.AsTreeItem(),
            () => "notes.md in the Spec files tree; tree items: "
                + string.Join(", ", filesTree.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Select(i => $"\"{i.Properties.Name.ValueOrDefault}\"")));
        notes.Select();

        var itemsTree = app.Window.FindFirstDescendant(app.By.ByAutomationId("ItemsTree"));
        Assert.NotNull(itemsTree);
        AppSession.WaitFor(
            () => itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("Notes"))),
            "the notes.md checklist (\"Notes\") after picking it in the Spec files tree");
        Assert.Null(itemsTree.FindFirstDescendant(app.By.ByName("First task")));

        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);

        // The app is shared by this class's tests: go back to TODO.md for the check-and-save test.
        filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("TODO.md")))!.AsTreeItem().Select();
        AppSession.WaitFor(
            () => itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("First task"))),
            "the TODO.md checklist again");
    }

    // specs/spec-todo T33 / AC-10: plain list items are checklist items; checking one and saving
    // writes [x] into that step and its sub-step only.
    [Fact]
    public void SpecTodo_CheckingAPlainListStepAndSaving_WritesItsBoxes()
    {
        app.NavigateTo("ToDo");

        var filesTree = AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByAutomationId("SpecFilesTree")),
            "the Spec files tree");
        // docs/plan.md sits under a folder node, which starts collapsed.
        AppSession.WaitFor(
            () => filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("docs")))?.AsTreeItem(),
            "the docs folder in the Spec files tree").Expand();
        AppSession.WaitFor(
            () => filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("plan.md")))?.AsTreeItem(),
            () => "docs/plan.md in the Spec files tree; tree items: "
                + string.Join(", ", filesTree.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Select(i => $"\"{i.Properties.Name.ValueOrDefault}\""))).Select();

        var itemsTree = app.Window.FindFirstDescendant(app.By.ByAutomationId("ItemsTree"));
        Assert.NotNull(itemsTree);

        // The plan's "# Plan" heading is a group node; its steps are inside it.
        AppSession.WaitFor(
            () => itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("Plan")))?.AsTreeItem(),
            "the plan's \"Plan\" heading").Expand();
        var step = AppSession.WaitFor(
            () => itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("Foundation step"))),
            () => "\"Foundation step\" in the plan's checklist; tree items: "
                + string.Join(", ", itemsTree.FindAllDescendants(app.By.ByControlType(ControlType.TreeItem)).Select(i => $"\"{i.Properties.Name.ValueOrDefault}\"")));
        Assert.NotNull(itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("Polish step"))));
        var checkBox = AppSession.WaitFor(
            () => step.FindFirstDescendant(app.By.ByControlType(ControlType.CheckBox))?.AsCheckBox(),
            "the \"Foundation step\" row's check box");
        Assert.Equal(ToggleState.Off, checkBox.ToggleState);

        checkBox.Toggle();

        var saveButton = app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Button).And(app.By.ByName("Save")))!.AsButton();
        AppSession.WaitFor(() => saveButton.IsEnabled ? saveButton : null, "Save to be enabled by the pending change");
        saveButton.Invoke();

        var expected = AppSession.PlanText
            .Replace("1. Foundation step", "1. [x] Foundation step", StringComparison.Ordinal)
            .Replace("   - Plain sub-step", "   - [x] Plain sub-step", StringComparison.Ordinal);
        AppSession.WaitFor(
            () => File.ReadAllText(app.PlanPath) == expected ? saveButton : null,
            () => $"plan.md to hold the checked step and sub-step only; it holds:\n{File.ReadAllText(app.PlanPath)}");

        PageChecks.AssertControlsHaveNames(app);
        PageChecks.AssertHealthy(app);

        // The app is shared by this class's tests: go back to TODO.md for the check-and-save test.
        filesTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("TODO.md")))!.AsTreeItem().Select();
        AppSession.WaitFor(
            () => itemsTree.FindFirstDescendant(app.By.ByControlType(ControlType.TreeItem).And(app.By.ByName("First task"))),
            "the TODO.md checklist again");
    }

    [Fact]
    public void CtrlP_OpensQuickOpen_AndEscapeClosesIt()
    {
        app.NavigateTo("History");
        app.BringToFront();

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_P);
        AppSession.WaitFor(() => app.Window.FindFirstDescendant(app.By.ByAutomationId("QuickOpenQueryBox")), "the Quick Open box");

        app.BringToFront();
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        AppSession.WaitFor(
            () => app.Window.FindFirstDescendant(app.By.ByAutomationId("QuickOpenQueryBox")) == null ? app.Window : null,
            "the Quick Open box to close");

        PageChecks.AssertHealthy(app);
    }

    // The panel starts shut; it once "reopened" at its 0 px starting width.
    [Fact]
    public void Explorer_AgentPanel_StartsShut_AndTheAgentButtonOpensIt()
    {
        app.NavigateTo("Explorer");
        var findPresetBox = () => app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.ComboBox).And(app.By.ByName("Preset")));
        var agentButton = app.Window.FindFirstDescendant(app.By.ByControlType(ControlType.Button).And(app.By.ByName("Agent")));
        Assert.NotNull(agentButton);
        Assert.Null(findPresetBox());

        agentButton.Patterns.Invoke.Pattern.Invoke();

        var presetBox = AppSession.WaitFor(findPresetBox, "the Agent panel's Preset box");
        Assert.True(presetBox.BoundingRectangle.Width > 0);
        PageChecks.AssertControlsFitTheWindowWidth(app);

        agentButton.Patterns.Invoke.Pattern.Invoke();
        AppSession.WaitFor(() => findPresetBox() == null ? app.Window : null, "the Agent panel to close");
        PageChecks.AssertHealthy(app);
    }
}
