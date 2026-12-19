using Avalonia.Controls;
using Avalonia.VisualTree;
using Paarde.Avalonia.Services;
using Paarde.Avalonia.Views;
using Paarde.Core.Specs;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/spec-closed-loop T27 (R4.2–R4.7, NFR-6): the Verify card on the Test step with every kind
// of evidence, then the Close dialog. The card is driven by a view model with a canned agent, since
// the render session has no CLI.
public partial class FlowPagesRenderTests
{
    private const string VerifyRequirements =
        "# Requirements\n\n## R1 Todos\n\n- **R1.1** Add a todo.\n- **R1.2** List the todos.\n- **R1.3** Mark one done.\n"
        + "- **R1.4** Works offline.\n- **R1.5** Sync to the cloud.\n- **R1.6** Undo a delete.\n";

    private const string VerifyAgentAnswer =
        """{"items":[{"id":"R1.2","verdict":"met","reason":"TodoList.Items returns them in order.","references":["src/TodoList.cs:14"]},"""
        + """{"id":"R1.3","verdict":"not_met","reason":"No command marks a todo done.","references":[]}]}""";

    private async Task VerifyCheckpointsAsync(SpecStepViewModel spec, Window window)
    {
        var shell = session.Shell;
        var trace = spec.Trace!;
        var folder = spec.Workspace!.Spec.FolderPath!;
        var projectRoot = spec.Workspace.ProjectFolder!;
        var requirementsPath = Path.Combine(folder, "requirements.md");
        var oldRequirements = File.ReadAllText(requirementsPath);
        var testFile = Path.Combine(projectRoot, "Todo.Tests", "TodoTests.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(testFile)!);
        File.WriteAllText(testFile, "class TodoTests { void R1_1_AddsATodo() { } }\n");
        File.WriteAllText(requirementsPath, VerifyRequirements);
        spec.Workspace.Reload();
        trace.RescanCommand.Execute(null);
        for (var i = 0; i < 100 && trace.IsScanning; i++)
        {
            await Task.Delay(20);
        }

        var verify = new VerifySpecViewModel(trace, new CannedVerifyAgent(VerifyAgentAnswer))
        {
            CheckRun = new CheckRunSummary(DateTimeOffset.Now, true, 4, 4),
        };
        await verify.AskAgentCommand.ExecuteAsync(null);
        VerifyItemViewModel Item(string id) => verify.Items.Single(i => i.Id == id);
        Item("R1.4").NoteDraft = "Tried it with the network off.";
        Item("R1.4").SignOffCommand.Execute(null);
        Item("R1.5").NoteDraft = "Moved to v2.";
        Item("R1.5").MarkNotMetCommand.Execute(null);

        var host = shell.FindDescendant<ContentControl>("VerifySpec");
        VerifySpecView? view = null;
        await Checkpoint("Test step, verify the spec", () => host!.Content = verify, () =>
        {
            view = host?.GetVisualDescendants().OfType<VerifySpecView>().FirstOrDefault();
            Expect(view is { IsEffectivelyVisible: true } && view.FindDescendant<Border>("VerifyCard") is { IsEffectivelyVisible: true }, "the Verify card");
            var kinds = verify.Items.Select(i => i.Evidence).ToList();
            Expect(kinds.SequenceEqual([EvidenceKind.Tested, EvidenceKind.AgentMet, EvidenceKind.AgentNotMet, EvidenceKind.SignedOff, EvidenceKind.UserNotMet, EvidenceKind.None]),
                $"one row per kind of evidence, got {string.Join(", ", kinds)}");
            var chips = view?.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("evidence")).ToList() ?? [];
            Expect(chips.Count == 6, $"six evidence chips, got {chips.Count}");
            Expect(chips.Count(c => c.Classes.Contains("success")) == 3 && chips.Count(c => c.Classes.Contains("caution")) == 2,
                "three met chips and two not-met ones");
            Expect(shell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "→ src/TodoList.cs:14"), "the agent's reference");
            Expect(view?.FindDescendant<Button>("CloseSpecButton") is { IsEffectivelyEnabled: false }, "Close spec disabled while items are open");
            var more = view?.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("verify-more")).ToList() ?? [];
            Expect(more.Count == 6 && more.All(b => b.Focusable && b.IsTabStop), "a focusable ⋯ button on every row");
        });

        var dialog = CloseSpecDialog.Create(verify);
        await Checkpoint("Test step, close with exceptions", () => _ = dialog.ShowAsync(window), () =>
        {
            var body = window.GetVisualDescendants().OfType<CloseSpecView>().FirstOrDefault();
            Expect(body is { IsEffectivelyVisible: true }, "the Close dialog's body");
            var notes = body?.GetVisualDescendants().OfType<TextBox>().ToList() ?? [];
            Expect(notes.Count == 3, $"a note box for R1.3, R1.5 and R1.6, got {notes.Count}");
            Expect(!dialog.IsPrimaryButtonEnabled, "Close disabled until every item has a note");
            foreach (var item in verify.OpenItems)
            {
                item.ExceptionNote = "Planned for v2.";
            }

            Expect(dialog.IsPrimaryButtonEnabled, "Close enabled once every item has a note");
        });
        dialog.Hide();
        await FlowRenderSession.SettleAsync();

        // Put the project back the way the later checkpoints expect it.
        Item("R1.4").ClearCommand.Execute(null);
        Item("R1.5").ClearCommand.Execute(null);
        host!.Content = App.GetService<TestViewModel>().Verify;
        File.WriteAllText(requirementsPath, oldRequirements);
        Directory.Delete(Path.GetDirectoryName(testFile)!, recursive: true);
        spec.Workspace.Reload();
    }

    private sealed class CannedVerifyAgent(string output) : IVerifyAgent
    {
        public Task<VerifyAgentResult> RunAsync(string prompt, string workingDirectory, string title, CancellationToken cancellationToken) =>
            Task.FromResult(new VerifyAgentResult(output, "render-run"));
    }
}
