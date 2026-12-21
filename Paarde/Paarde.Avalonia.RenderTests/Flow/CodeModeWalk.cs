using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paarde.Avalonia.Controls;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Workbench;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/code-mode T24 (AC-1, AC-7, AC-10, NFR-2): the shell in Code mode. The start page with the
// step tab, stepper and Flow window gone; a file open with its path on the toolbar; the switch at
// Minimal density and in dark; then back to Spec mode with the step where it was.
public partial class FlowPagesRenderTests
{
    private async Task WalkCodeModeAsync()
    {
        var shell = session.Shell;
        var window = (Window)TopLevel.GetTopLevel(shell)!;
        var mode = App.GetService<IWorkModeService>();
        var themes = App.GetService<IThemeSelectorService>();
        var documents = shell.ViewModel.Documents;
        var toolbar = shell.FindDescendant<MainToolbar>("Toolbar") ?? shell.GetVisualDescendants().OfType<MainToolbar>().First();
        // The walk before leaves tool page tabs open; the start page shows only with none.
        foreach (var open in documents.Documents.Where(d => d.CanClose).ToList())
        {
            documents.CloseCommand.Execute(open);
        }

        documents.SelectStep();
        var stepBefore = shell.ViewModel.FlowRail.Steps.FirstOrDefault(s => s.IsCurrent)?.Title;

        var firstSwitch = TimeSpan.Zero;
        var switchTime = TimeSpan.Zero;
        await Checkpoint("Code mode, start page", () =>
        {
            // NFR-2: the switch itself and the layout pass after it. The first switch also builds the
            // start page and the Agent panel (about 100 ms headless), so it gets a looser guard; the
            // budget is for a switch once both modes' views exist, which "no view rebuilt" describes.
            firstSwitch = TimeSwitch(WorkMode.Code);
            TimeSwitch(WorkMode.Spec);
            switchTime = TimeSwitch(WorkMode.Code);
        }, () =>
        {
            Expect(firstSwitch < TimeSpan.FromMilliseconds(250), $"the first switch under 250 ms, took {firstSwitch.TotalMilliseconds:0} ms");
            Expect(switchTime < TimeSpan.FromMilliseconds(100), $"the switch under 100 ms, took {switchTime.TotalMilliseconds:0} ms");
            Expect(shell.ViewModel.Toolbar.IsCodeMode, "Code mode");
            Expect<CodeStartView>("the start page");
            Expect(shell.FindDescendant<ListBox>("TabsList")?.Items.OfType<StepDocument>().Any() == false, "no step tab");
            Expect(!shell.GetVisualDescendants().OfType<FlowToolWindow>().Any(v => v.IsEffectivelyVisible), "no Flow tool window");
            Expect(toolbar.FindDescendant<ItemsControl>("Stepper") is { IsVisible: false }, "no stepper");
            Expect(toolbar.FindDescendant<ItemsControl>("FileBreadcrumb") is { IsVisible: true }, "the project breadcrumb");
            Expect(toolbar.FindDescendant<RadioButton>("CodeSegment") is { IsChecked: true }, "the Code segment checked");
            Expect(shell.GetVisualDescendants().OfType<CodeStartView>().Any(v => v.FindDescendant<FluentAvalonia.UI.Controls.InfoBar>("Intro")?.IsOpen == true), "the Code mode intro");
            Expect(!shell.GetVisualDescendants().OfType<ToolStrip>().Any(s => s.GetVisualDescendants().OfType<global::Avalonia.Controls.Primitives.ToggleButton>()
                .Any(b => b.IsEffectivelyVisible && global::Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("Flow") == true)), "no Flow strip button");
            ExpectShellFits(window);
        });

        var file = Directory.EnumerateFiles(session.ProjectFolder).First();
        await Checkpoint("Code mode, file open", () => documents.OpenFile(file), () =>
        {
            Expect(documents.Selected is FileDocument, "the file's tab selected");
            Expect(!shell.GetVisualDescendants().OfType<CodeStartView>().Any(v => v.IsEffectivelyVisible), "the start page gone");
            Expect<FileDocumentView>("the file's editor");
            Expect(shell.ViewModel.Toolbar.FileBreadcrumb.LastOrDefault() == Path.GetFileName(file), "the file on the toolbar");
            ExpectShellFits(window);
        });

        // AC-7, design §9: a Code-session result for the open file. It lands in the Code session's own
        // store (R5.9), so the editor gets a diff gutter and the Agent panel turns to Review.
        var sessions = App.GetService<AgentSessions>();
        var panel = App.GetService<AssistantPanelViewModel>();
        var original = File.ReadAllText(file);
        var proposed = original + "\nAdd, list and tick off to-dos.\n";
        await Checkpoint("Code mode, agent result", () =>
            sessions.Code.Results.SetResult("Describes what the CLI does.",
                [new ProposedFileChangeViewModel(Path.GetFileName(file), proposed, original)], session.ProjectFolder), () =>
        {
            Expect(documents.Selected is FileDocument { Tab.PendingChange: not null }, "the proposal on the open file");
            Expect(shell.GetVisualDescendants().OfType<DiffHunkGutterMargin>().Any(m => m.IsEffectivelyVisible && m.Bounds.Width > 0), "the diff gutter");
            Expect(panel.SelectedTabIndex == 1, "the Agent panel on Review");
            Expect(!shell.GetVisualDescendants().OfType<CodeEditor>().Any(e => e.IsGhostTextPending), "no ghost-text agent call for the proposal");
            Expect(App.GetService<IPromptResultStore>().Files.Count == 0, "nothing in the Spec session's store");
            ExpectShellFits(window);
        });
        sessions.Code.Results.SetResult(string.Empty, [], session.ProjectFolder);
        panel.ShowCompose();

        await Checkpoint("Code mode, Minimal toolbar", () => window.Width = 1000, () =>
        {
            Expect(shell.ViewModel.Toolbar.Density == ToolbarDensity.Minimal, "the Minimal toolbar");
            Expect(toolbar.FindDescendant<RadioButton>("CodeSegment") is { IsEffectivelyVisible: true }, "the switch still there");
            ExpectShellFits(window);
        });
        window.Width = 1400;

        var themeBefore = themes.Theme;
        await Checkpoint("Code mode, dark", () => _ = themes.SetThemeAsync(AppTheme.Dark), () => ExpectShellFits(window));
        await themes.SetThemeAsync(themeBefore);

        // AC-7: back to Spec mode, the step and the Flow window are where they were.
        await Checkpoint("Spec mode again", () => mode.Set(WorkMode.Spec), () =>
        {
            // The file stays the active tab (R6.4); the step tab is back in the strip beside it.
            Expect(documents.VisibleDocuments.Contains(documents.Step), "the step tab back");
            Expect(shell.ViewModel.FlowRail.Steps.FirstOrDefault(s => s.IsCurrent)?.Title == stepBefore, $"still on {stepBefore}");
            Expect(toolbar.FindDescendant<ItemsControl>("Stepper") is { IsVisible: true }, "the stepper");
            Expect(toolbar.FindDescendant<ItemsControl>("FileBreadcrumb") is { IsVisible: false }, "no breadcrumb");
            Expect(documents.VisibleDocuments.OfType<FileDocument>().Any(), "the file's tab still open");
            ExpectShellFits(window);
        });

        documents.CloseCommand.Execute(documents.VisibleDocuments.OfType<FileDocument>().First());
        documents.SelectStep();

        await WalkBridgesAsync(window);
    }

    // T24 (AC-9, AC-10): the two bridges. A chat turned into a new spec card, and an open task
    // edited by hand with the task bar above the editor.
    private async Task WalkBridgesAsync(Window window)
    {
        var shell = session.Shell;
        var mode = App.GetService<IWorkModeService>();
        var sessions = App.GetService<AgentSessions>();
        var panel = App.GetService<AssistantPanelViewModel>();
        var spec = App.GetService<SpecStepViewModel>();
        var documents = shell.ViewModel.Documents;

        mode.Set(WorkMode.Code);
        sessions.Code.Chat!.Prompts.Add("Add a --json flag to the list command");
        await Checkpoint("Code mode, Turn into a spec", () => panel.TurnIntoSpecCommand.Execute(null), () =>
        {
            Expect(!mode.IsCode, "back in Spec mode");
            Expect(spec.FeatureDescription.Contains("--json flag"), "the chat in the new spec's description");
            Expect<SpecStepView>("the Spec step");
            ExpectShellFits(window);
        });
        spec.CancelNewSpecCommand.Execute(null);
        sessions.Code.Chat.Prompts.Clear();

        var manual = App.GetService<ManualTaskService>();
        var bar = App.GetService<ManualTaskBarViewModel>();
        // R9.1 offers Edit code by hand only once Build may start, and the walk never approves the
        // todo spec. This runs last, so approve every phase on disk here and reopen the spec.
        await ApproveTodoSpecAsync(spec);
        var task = manual.NextEditable();
        Expect(task is not null, "an open task to edit by hand");
        if (task is null)
        {
            return;
        }

        await Checkpoint("Code mode, editing a task by hand", () => bar.EditByHandCommand.Execute(task.Id), () =>
        {
            Expect(mode.IsCode, "Code mode");
            Expect(shell.FindDescendant<ManualTaskBar>("TaskBar") is { IsEffectivelyVisible: true }, "the task bar");
            Expect(bar.Title.StartsWith($"Working on {task.Id}", StringComparison.Ordinal), "the task on the bar");
            Expect(shell.ViewModel.Toolbar.HasManualTask, "the toolbar's task badge");
            ExpectShellFits(window);
        });

        await Checkpoint("Spec mode, task still going", () => bar.BackToSpecCommand.Execute(null), () =>
        {
            Expect(!mode.IsCode, "Spec mode");
            Expect(shell.FindDescendant<ManualTaskBar>("TaskBar") is { IsEffectivelyVisible: false }, "no task bar in Spec mode");
            Expect(shell.ViewModel.Toolbar.HasManualTask, "the badge still on");
        });

        await bar.StopCommand.ExecuteAsync(null);
        foreach (var file in documents.VisibleDocuments.OfType<FileDocument>().ToList())
        {
            documents.CloseCommand.Execute(file);
        }

        documents.SelectStep();
    }

    private static TimeSpan TimeSwitch(WorkMode target)
    {
        var mode = App.GetService<IWorkModeService>();
        var clock = Stopwatch.StartNew();
        mode.Set(target);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
        return clock.Elapsed;
    }

    private async Task ApproveTodoSpecAsync(SpecStepViewModel spec)
    {
        var folder = Path.Combine(session.ProjectFolder, "specs", "todo");
        var status = new SpecStatus { Kind = SpecKind.Full };
        var approvedAt = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        foreach (var phase in new[] { SpecPhase.Requirements, SpecPhase.Design, SpecPhase.Tasks })
        {
            var content = File.ReadAllText(Path.Combine(folder, SpecFolder.FileNameFor(phase)));
            approvedAt = approvedAt.AddMinutes(11);
            status.SetApproval(phase, new PhaseApproval(approvedAt, SpecContentHash.ComputeFor(phase, content)));
        }

        SpecStatusFile.Write(folder, status);
        var todo = spec.Specs.First(s => s.Name == "todo");
        var source = App.GetService<IFlowSpecSource>();
        spec.SelectedSpec = null;
        spec.SelectedSpec = todo;
        for (var i = 0; i < 100 && source.GetBuildContext() is not { Gate.CanBuild: true }; i++)
        {
            await Task.Delay(20);
        }
    }
}
