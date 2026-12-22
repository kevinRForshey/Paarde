using Paarde.Presentation.Models;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.CodeMode;

// specs/code-mode T12 (R5.1, R5.2): the Code prompt's file and selection chips.
public class CodePromptBuilderTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "proj");

    [Fact]
    public void NoFile_NoChips() =>
        Assert.Empty(CodePromptBuilder.ChipsFor(null, new EditorSelection(1, 1, "x"), Root));

    [Fact]
    public void File_IsShownInsideTheProject()
    {
        var chip = Assert.Single(CodePromptBuilder.ChipsFor(Path.Combine(Root, "src", "A.cs"), null, Root));

        Assert.Equal(PromptContextKind.File, chip.Kind);
        Assert.Equal(Path.Combine("src", "A.cs"), chip.Label);
    }

    [Fact]
    public void FileOutsideTheProject_KeepsItsFullPath()
    {
        var outside = Path.Combine(Path.GetTempPath(), "other", "B.cs");

        Assert.Equal(outside, Assert.Single(CodePromptBuilder.ChipsFor(outside, null, Root)).Label);
    }

    [Fact]
    public void Selection_AddsAChipWithItsLines()
    {
        var chips = CodePromptBuilder.ChipsFor(Path.Combine(Root, "A.cs"), new EditorSelection(3, 5, "int x;"), Root);

        var selection = chips[1];
        Assert.Equal(PromptContextKind.Selection, selection.Kind);
        Assert.Equal("A.cs:3-5", selection.Label);
        Assert.Contains("lines 3-5 of A.cs", selection.Context);
        Assert.Contains("int x;", selection.Context);
    }

    [Fact]
    public void LongSelection_IsCut()
    {
        var text = new string('x', CodePromptBuilder.MaxSelectionLength + 100);

        var chip = CodePromptBuilder.ChipsFor(Path.Combine(Root, "A.cs"), new EditorSelection(1, 1, text), Root)[1];

        Assert.Contains("cut short", chip.Context);
        Assert.True(chip.Context.Length < text.Length);
    }

    [Fact]
    public void Compose_WithoutChips_IsThePromptAsTyped() =>
        Assert.Equal("Fix it", CodePromptBuilder.Compose("Fix it", []));

    [Fact]
    public void Compose_PutsTheContextFirst_AndAddsNoSpecText()
    {
        var chips = CodePromptBuilder.ChipsFor(Path.Combine(Root, "A.cs"), null, Root);

        var prompt = CodePromptBuilder.Compose("Fix it", chips);

        Assert.StartsWith("Context:\n- The file open in the editor is A.cs.", prompt);
        Assert.EndsWith("\n\nFix it", prompt);
        Assert.DoesNotContain("spec", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("task", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RemovedChip_IsNotSent_UntilItsFileChanges()
    {
        var editor = new FakeActiveEditorContext();
        var folder = new FakeWorkingDirectoryContext();
        folder.SetCurrent(Root);
        var chips = new PromptContextChipsViewModel(editor, folder);

        editor.SetActiveDocument(Path.Combine(Root, "A.cs"), null);
        chips.RemoveCommand.Execute(Assert.Single(chips.Chips));

        Assert.False(chips.HasChips);
        Assert.Equal("Fix it", chips.Decorate("Fix it"));

        editor.SetActiveDocument(Path.Combine(Root, "B.cs"), null);
        Assert.Equal("B.cs", Assert.Single(chips.Chips).Label);
    }

    [Fact]
    public void Selection_FollowsTheEditor()
    {
        var editor = new FakeActiveEditorContext();
        var chips = new PromptContextChipsViewModel(editor, new FakeWorkingDirectoryContext());
        editor.SetActiveDocument(Path.Combine(Root, "A.cs"), null);

        editor.SetSelection(new EditorSelection(2, 2, "y"));
        Assert.Equal(2, chips.Chips.Count);

        editor.SetSelection(null);
        Assert.Single(chips.Chips);
    }
}
