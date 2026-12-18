using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Core.Contracts.Services;
using Paarde.Core.ViewModels;
using Paarde.Presentation.ViewModels;

namespace Paarde.Avalonia.RenderTests.Flow;

// The Build review's file column is a fixed 280 px and doesn't clip, so a control wider than it
// draws over the splitter and the step list (the "Export as HTML" button did, in the README's
// build-review.png). Every visible control in the column must end before the splitter starts.
[Collection("Flow render")]
public class ReviewPanelLayoutRenderTests(FlowRenderSession session)
{
    [Fact]
    public Task FileColumn_ControlsStayLeftOfTheSplitter() => session.RunAsync(async () =>
    {
        var results = App.GetService<IPromptResultStore>();
        Window? window = null;
        try
        {
            session.ClearBindingErrors();
            results.SetResult(
                "Adds `todo export <file>`.",
                [new ProposedFileChangeViewModel("src/ExportCommand.cs", "a\nb\nc\nd\n", "a\n")],
                session.ProjectFolder);
            await FlowRenderSession.SettleAsync();

            var tutorial = App.GetService<TutorialViewModel>();
            tutorial.SelectedFileListItem = tutorial.Files[0];
            var panel = new ReviewPanelControl { DataContext = tutorial };
            window = new Window { Content = panel, Width = 1100, Height = 760 };
            window.Show();
            await FlowRenderSession.SettleAsync(12);

            var splitter = panel.FindDescendant<GridSplitter>("FileListSplitter")!;
            var splitterLeft = splitter.TranslatePoint(default, panel)!.Value.X;
            var column = splitter.GetVisualParent()!.GetVisualChildren().OfType<Control>().First(c => Grid.GetColumn(c) == 0);

            var overflowing = column.GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0)
                .Select(c => (Control: c, Right: c.TranslatePoint(new Point(c.Bounds.Width, 0), panel)!.Value.X))
                .Where(c => c.Right > splitterLeft + 0.5)
                .Select(c => $"{c.Control.GetType().Name} '{c.Control.Name}' ends at {c.Right:0} px, splitter at {splitterLeft:0} px")
                .ToList();

            session.SaveScreenshot("Build review, file column", window);
            Assert.True(overflowing.Count == 0, string.Join(Environment.NewLine, overflowing));
            Assert.True(session.BindingErrors.Count == 0, string.Join(Environment.NewLine, session.BindingErrors));
        }
        finally
        {
            // Close first: an open panel stays bound to the shared TutorialViewModel, and the
            // reset below would then be a binding error in whichever render test runs next.
            window?.Close();
            await FlowRenderSession.SettleAsync();
            results.SetResult(string.Empty, [], session.ProjectFolder);
            await FlowRenderSession.SettleAsync();
        }
    });
}
