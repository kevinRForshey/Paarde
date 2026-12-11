using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Review;
using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/sdd-workflow T31 (NFR-1, NFR-4): every flow page, in its main states, renders in the real
// shell with no binding errors. One walk, in order, because the session is shared and a project
// can't be closed again once it's open; each checkpoint is reported by name if it fails.
[Collection("Flow render")]
public class FlowPagesRenderTests(FlowRenderSession session)
{
    private readonly List<string> _failures = [];

    [Fact]
    public Task EachFlowPage_RendersWithoutBindingErrors() => session.RunAsync(async () =>
    {
        await session.StartShellAsync();
        var coordinator = App.GetService<IFlowCoordinator>();
        var shell = session.Shell;

        // Project step, first start: no project, How Paarde works card showing.
        await Checkpoint("Project step, no project", () => { }, () =>
        {
            Expect<MainView>("the Project page");
            Expect(shell.FindDescendant<Border>("HowItWorksCard")?.IsVisible == true, "the How Paarde works card");
        });

        await Checkpoint("Project step, project open", () =>
            App.GetService<IWorkingDirectoryContext>().SetCurrent(session.ProjectFolder),
            () => Expect<MainView>("the Project page"));

        var spec = App.GetService<SpecStepViewModel>();
        await Checkpoint("Spec step, requirements", () => coordinator.GoTo(FlowStep.Spec), () =>
        {
            Expect<SpecStepView>("the Spec page");
            Expect(spec.Workspace is not null, "the todo spec loaded");
            Expect(coordinator.SpecProgress == "Requirements · 1/3", $"rail text 'Requirements · 1/3', got '{coordinator.SpecProgress}'");
        });

        // specs/clean-flow-ui R3.6: the instruction box opens in place of the old Expander.
        await Checkpoint("Spec step, ask for changes", () => spec.Workspace!.SelectedPhase.AskForChangesCommand.Execute(null), () =>
            Expect(shell.GetVisualDescendants().OfType<TextBox>().Any(t => t.IsEffectivelyVisible
                && AutomationProperties.GetName(t) == "What to change"), "the What to change box"));
        spec.Workspace!.SelectedPhase.CancelReviseCommand.Execute(null);

        var why = shell.FindDescendant<Button>("WhyThisStepButton");
        await Checkpoint("Spec step, why this step", () => why?.Flyout?.ShowAt(why), () =>
            Expect(why?.Flyout?.IsOpen == true, "the Why this step? flyout open"));
        why?.Flyout?.Hide();

        foreach (var phase in new[] { SpecPhase.Design, SpecPhase.Tasks })
        {
            await Checkpoint($"Spec step, {phase}", () => spec.Workspace!.SelectedPhase = spec.Workspace[phase],
                () => Expect<SpecStepView>("the Spec page"));
        }

        // specs/ease-of-use T1–T3 (R9.1–R9.4): at 1000 px every phase tab fits, task rows show the
        // reference as a chip only, and the locked Tasks phase offers the first unapproved phase.
        var narrow = (Window)shell.GetVisualRoot()!;
        await Checkpoint("Spec step, tasks locked at 1000 px", () => narrow.Width = 1000, () =>
        {
            var phases = shell.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Classes.Contains("phase") && b.IsEffectivelyVisible).ToList();
            Expect(phases.Count == 3, $"three phase tabs, got {phases.Count}");
            var page = shell.GetVisualDescendants().OfType<SpecStepView>().First();
            foreach (var button in phases)
            {
                var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), page)?.X ?? double.MaxValue;
                Expect(right <= page.Bounds.Width && button.Bounds.Width >= button.DesiredSize.Width - 1,
                    $"phase tab '{button.Content}' not clipped");
            }

            Expect(!shell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains("_(R1.1)_") == true),
                "no raw _(R1.1)_ suffix in task rows");
            Expect(spec.FlowPrimaryLabel == "Open the requirements →", $"footer 'Open the requirements →', got '{spec.FlowPrimaryLabel}'");
            var primary = shell.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("flow-primary"));
            Expect(primary?.IsEffectivelyEnabled == true, "the footer primary enabled");
        });
        narrow.Width = 1400;

        // specs/clean-flow-ui T20 (R4.10): with review enforced, the quiz card sits beside the
        // document from 1200 px and above it below that.
        var window = (Window)shell.GetVisualRoot()!;
        var requirements = spec.Workspace![SpecPhase.Requirements];
        await Checkpoint("Spec step, quiz beside the document", () =>
        {
            spec.Workspace!.SelectedPhase = requirements;
            requirements.ApprovalCheck = ReviewRenderStubs.ApprovalCheck(session.ProjectFolder, SpecPhase.Requirements,
                "specs/todo/requirements.md", requirements.DocumentText);
            window.Width = 1700;
        }, () =>
        {
            Expect(shell.FindDescendant<StackPanel>("PageColumn")?.Classes.Contains("quiz-wide") == true, "the quiz beside the document");
            Expect(shell.GetVisualDescendants().OfType<ReviewQuizControl>().Any(q => q.IsEffectivelyVisible), "the quiz card");
            Expect(requirements.ApprovalCheck?.Quiz.ProgressText == "Question 1 of 3", $"'Question 1 of 3', got '{requirements.ApprovalCheck?.Quiz.ProgressText}'");
            Expect(spec.FlowPrimaryLabel == "Answer 3 questions to approve", $"footer 'Answer 3 questions to approve', got '{spec.FlowPrimaryLabel}'");
        });

        await Checkpoint("Spec step, quiz above the document", () => window.Width = 1000, () =>
            Expect(shell.FindDescendant<StackPanel>("PageColumn")?.Classes.Contains("quiz-wide") == false, "the quiz above the document"));

        await Checkpoint("Spec step, quiz wrong answer", () =>
        {
            var question = requirements.ApprovalCheck!.Quiz.Question;
            question.Choose((question.Options.Single(o => o.Text == question.Current!.Options[question.Current.CorrectIndex]).Index + 1) % 4);
            question.SubmitCommand.Execute(null);
        }, () => Expect(requirements.ApprovalCheck!.Quiz.CanShowInDocument, "Show in document after a wrong answer"));

        requirements.ApprovalCheck = null;
        window.Width = 1400;

        await Checkpoint("Spec step, draft failed", () =>
            spec.Workspace!.SelectedPhase.DraftError = "The agent didn't write tasks.md.",
            () => { });

        await Checkpoint("Spec step, new spec form", () =>
        {
            spec.Workspace!.SelectedPhase.DraftError = null;
            spec.NewSpecCommand.Execute(null);
            spec.SpecName = "export";
            spec.FeatureDescription = "Export the list to CSV.";
        }, () => { });

        await Checkpoint("Build step", () =>
        {
            spec.CancelNewSpecCommand.Execute(null);
            App.GetService<BuildStepViewModel>().PrepareFromSpec();
            coordinator.GoTo(FlowStep.Implement);
        }, () =>
        {
            Expect<BuildStepView>("the Build page");
            // specs/ease-of-use T8, T9 (R4.1, R4.2): the requirements aren't approved, so Build
            // waits on them and its primary goes straight there.
            var build = App.GetService<BuildStepViewModel>();
            Expect(build.FlowPrimaryLabel == "Open the requirements →", $"footer 'Open the requirements →', got '{build.FlowPrimaryLabel}'");
            Expect(coordinator.BuildWaitingReason == SpecGate.ApproveRequirementsFirst, $"Build waiting on the requirements, got '{coordinator.BuildWaitingReason}'");
            Expect(build.FlowHelp == SpecGate.ApproveRequirementsFirst, $"help names the requirements, got '{build.FlowHelp}'");
        });

        await Checkpoint("Test step", () => coordinator.GoTo(FlowStep.Test), () => Expect<TestView>("the Test page"));
        await Checkpoint("Save step", () => coordinator.GoTo(FlowStep.Git), () => Expect<GitView>("the Save page"));

        await Checkpoint("Tools flyout", () =>
        {
            var tools = shell.FindDescendant<Button>("ToolsButton")!;
            tools.Flyout!.ShowAt(tools);
        }, () => Expect(shell.FindDescendant<Button>("ToolsButton")!.Flyout!.IsOpen, "the Tools menu open"));

        shell.FindDescendant<Button>("ToolsButton")!.Flyout!.Hide();
        Assert.True(_failures.Count == 0, string.Join(Environment.NewLine, _failures));
    });

    private async Task Checkpoint(string name, Action act, Action check)
    {
        await FlowRenderSession.SettleAsync();
        session.ClearBindingErrors();
        act();
        await FlowRenderSession.SettleAsync();

        foreach (var error in session.BindingErrors)
        {
            _failures.Add($"{name}: binding error {error}");
        }

        _checkpoint = name;
        check();
        session.SaveScreenshot(name);
    }

    private string _checkpoint = "";

    private void Expect(bool condition, string what)
    {
        if (!condition)
        {
            _failures.Add($"{_checkpoint}: expected {what}");
        }
    }

    private void Expect<TView>(string what) where TView : Control =>
        Expect(session.Shell.GetVisualDescendants().OfType<TView>().Any(v => v.IsEffectivelyVisible), what);
}

internal static class RenderTreeExtensions
{
    public static T? FindDescendant<T>(this Control root, string name) where T : Control =>
        root.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);
}
