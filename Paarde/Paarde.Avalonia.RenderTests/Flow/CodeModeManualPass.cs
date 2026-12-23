using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using Paarde.Avalonia.Controls;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Workbench;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/code-mode T26: the acceptance criteria AC-1 to AC-11, walked in the real shell. Off unless
// PAARDE_MANUAL_PASS names a folder holding two git projects, todo-a (an approved spec, list-command,
// with T2 and T3 open) and notes-b. Run it twice, with PAARDE_RENDER_APPDATA set to the same settings
// folder both times; the second run is a new process over the first run's settings, so it is a real
// restart (AC-4, AC-11):
//   PAARDE_MANUAL_PASS=<folder> PAARDE_RENDER_APPDATA=<folder>/appdata dotnet test Paarde.Avalonia.RenderTests --filter "FullyQualifiedName~CodeModeManualPass"
// Each run appends its findings to <folder>/report.md and its screenshots to <folder>/shots.
// Clicks and keys go through the headless window's input, and confirmation dialogs are answered on
// screen. The agent is stood in for by results set on the session's store, so AC-2 and AC-9 also
// need a run against the real Claude CLI.
[Collection("Flow render")]
public class CodeModeManualPass(FlowRenderSession session)
{
    private readonly List<string> _report = [];
    private readonly List<string> _failures = [];
    private readonly List<string> _agentCalls = [];
    private string _section = "";
    private string _folder = "";
    private int _shot;

    [Fact]
    public Task WalkAcceptanceCriteria() => session.RunAsync(async () =>
    {
        _folder = Environment.GetEnvironmentVariable("PAARDE_MANUAL_PASS") ?? "";
        if (_folder.Length == 0)
        {
            return;
        }

        var marker = Path.Combine(_folder, "run1.done");
        var secondRun = File.Exists(marker);
        await session.StartShellAsync();
        session.ClearBindingErrors();
        Line($"## Run {(secondRun ? 2 : 1)}, {DateTimeOffset.Now:yyyy-MM-dd HH:mm}");
        // Nothing here should call the agent; a call is noted under the section that made it.
        var activity = App.GetService<IBackgroundActivity>();
        activity.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IBackgroundActivity.Description) && activity.Description == ActivityTrackingRunner.ThinkingText)
            {
                _agentCalls.Add(_section);
                Check(false, $"the agent was called ({_section})");
            }
        };
        try
        {
            if (secondRun)
            {
                await AfterRestartAsync();
            }
            else
            {
                await BeforeRestartAsync();
                await File.WriteAllTextAsync(marker, "");
            }

            BindingErrorsSoFar();
        }
        catch (Exception ex)
        {
            Check(false, $"the walk stopped: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Line("");
            await File.AppendAllLinesAsync(Path.Combine(_folder, "report.md"), _report);
        }

        Assert.True(_failures.Count == 0, string.Join(Environment.NewLine, _failures));
    });

    private string ProjectA => Path.Combine(_folder, "todo-a");

    private string ProjectB => Path.Combine(_folder, "notes-b");

    private ShellView Shell => session.Shell;

    private Window Window => (Window)TopLevel.GetTopLevel(Shell)!;

    private static IWorkModeService Mode => App.GetService<IWorkModeService>();

    private static AgentSessions Sessions => App.GetService<AgentSessions>();

    private WorkbenchDocumentsViewModel Documents => Shell.ViewModel.Documents;

    private MainToolbar Toolbar => Shell.GetVisualDescendants().OfType<MainToolbar>().First();

    private async Task BeforeRestartAsync()
    {
        await OpenProjectAsync(ProjectA);
        await SelectSpecAsync();

        // AC-1: a fresh project in Spec mode; a click on Code.
        Section("AC-1");
        Check(!Mode.IsCode, "a fresh project opens in Spec mode");
        Check(Toolbar.FindDescendant<ItemsControl>("Stepper") is { IsVisible: true }, "the stepper shows");
        await ClickAsync(Toolbar.FindDescendant<RadioButton>("CodeSegment")!);
        var layout = App.GetService<WorkbenchLayoutViewModel>();
        Check(Mode.IsCode, "a click on Code switches to Code mode");
        Check(Toolbar.FindDescendant<ItemsControl>("Stepper") is { IsVisible: false }, "the stepper is gone");
        Check(!Documents.VisibleDocuments.OfType<StepDocument>().Any(), "the step tab is gone");
        Check(!Shell.GetVisualDescendants().OfType<FlowToolWindow>().Any(v => v.IsEffectivelyVisible), "the Flow window is gone");
        Check(layout.Left?.Id == ToolWindowCatalog.Project, $"Project opens on the left ({layout.Left?.Id})");
        Check(layout.Right?.Id == ToolWindowCatalog.Assistant, $"Agent opens on the right ({layout.Right?.Id})");
        Check(Shell.GetVisualDescendants().OfType<CodeStartView>().Any(v => v.IsEffectivelyVisible), "the start page shows");
        await ShotAsync("ac1-code-mode");

        // AC-6: Ctrl+Shift+M both ways, then Alt+2 from Code mode.
        Section("AC-6");
        await KeyAsync(Key.M, RawInputModifiers.Control | RawInputModifiers.Shift);
        Check(!Mode.IsCode, "Ctrl+Shift+M switches to Spec mode");
        await KeyAsync(Key.M, RawInputModifiers.Control | RawInputModifiers.Shift);
        Check(Mode.IsCode, "Ctrl+Shift+M switches back to Code mode");
        await KeyAsync(Key.D2, RawInputModifiers.Alt);
        Check(!Mode.IsCode, "Alt+2 in Code mode switches to Spec mode");
        Check(App.GetService<IFlowCoordinator>().CurrentStep == FlowStep.Spec, $"Alt+2 lands on the Spec step ({App.GetService<IFlowCoordinator>().CurrentStep})");
        await ShotAsync("ac6-alt2-spec-step");

        await RenameWithAgentAsync();
        await RequiredReviewAsync();
        await SpecReviewSurvivesAsync();
        await TurnIntoSpecAsync();
        await EditByHandAsync();
        await StartHandEditAndRememberModesAsync();
    }

    // AC-2: in Code mode, select a method in Program.cs and ask for a rename. The selection becomes a
    // chip; the proposal shows in the gutter and in Review; Apply writes it and Undo restores it.
    private async Task RenameWithAgentAsync()
    {
        Section("AC-2 (the agent stood in for)");
        Mode.Set(WorkMode.Code);
        var program = Path.Combine(ProjectA, "Program.cs");
        var original = await File.ReadAllTextAsync(program);
        Documents.OpenFile(program);
        await FlowRenderSession.SettleAsync(12);
        var editor = await FocusEditorAsync();
        var start = original.IndexOf("static int Execute", StringComparison.Ordinal);
        var end = original.IndexOf("return 0;", start, StringComparison.Ordinal) + "return 0;\n    }".Length;
        editor?.Select(start, end - start);
        await FlowRenderSession.SettleAsync(12);
        var chips = Sessions.Code.Prompt.Context?.Chips.Select(c => c.Kind).ToList() ?? [];
        Check(chips.Contains(PromptContextKind.File), "the open file is a context chip");
        Check(chips.Contains(PromptContextKind.Selection), "the selected method is a context chip");
        Sessions.Code.Prompt.PromptText = "rename this method to Run";
        var renamed = original.Replace("Execute(", "Run(", StringComparison.Ordinal);
        Sessions.Code.Results.SetResult("Renames `Execute` to `Run`.", [new ProposedFileChangeViewModel("Program.cs", renamed, original)], ProjectA);
        await FlowRenderSession.SettleAsync(12);
        Check(Documents.Selected is FileDocument { Tab.PendingChange: not null }, "the proposal is on Program.cs's tab");
        Check(Shell.GetVisualDescendants().OfType<DiffHunkGutterMargin>().Any(m => m.IsEffectivelyVisible && m.Bounds.Width > 0), "the diff gutter shows");
        Check(App.GetService<AssistantPanelViewModel>().SelectedTabIndex == 1, "the Agent panel shows Review");
        await ShotAsync("ac2-proposal");
        var dialogs = await AnswerDialogsAsync(Sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(program) == renamed, $"Apply writes the rename (dialogs: {string.Join("; ", dialogs)})");
        Check(Sessions.Code.Chat?.ChangedFiles.Contains("Program.cs") == true, "the chat log records Program.cs as changed");
        dialogs = await AnswerDialogsAsync(Sessions.Code.Review.UndoLastApplyCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(program) == original, $"Undo restores Program.cs (dialogs: {string.Join("; ", dialogs)})");
        Check(Sessions.Code.Chat?.ChangedFiles.Count == 0, "Undo takes Program.cs off the chat log");
        Check(App.GetService<IPromptResultStore>().Files.Count == 0, "nothing reached the Spec session's store");
        Sessions.Code.Results.SetResult(string.Empty, [], ProjectA);
        Sessions.Code.Prompt.PromptText = string.Empty;
        CloseFiles();
    }

    // AC-5: with review Required, a Code-mode proposal can't be applied until its file is ticked.
    private async Task RequiredReviewAsync()
    {
        Section("AC-5");
        var policy = App.GetService<IReviewPolicyProvider>();
        await policy.SaveLocalAsync(ReviewPolicy.Default with { Mode = ReviewMode.Required });
        var file = Path.Combine(ProjectA, "TodoList.cs");
        var original = await File.ReadAllTextAsync(file);
        var proposed = original.Replace("Items { get; }", "Items { get; init; }", StringComparison.Ordinal);
        Sessions.Code.Results.SetResult("Makes Items init-settable.", [new ProposedFileChangeViewModel("TodoList.cs", proposed, original)], ProjectA);
        await FlowRenderSession.SettleAsync(12);
        var review = Sessions.Code.CodeReview;
        Check(review.IsEnforced, "the Code session's review is enforced");
        Check(!review.CanApplyAll(), "Apply is blocked before the file is ticked");
        await AnswerDialogsAsync(Sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(file) == original, "Apply leaves the file alone while it's unticked");
        await ShotAsync("ac5-unticked");
        foreach (var item in review.Items.Where(i => i.NeedsCheckbox))
        {
            item.IsReviewed = true;
        }

        await FlowRenderSession.SettleAsync(6);
        Check(review.CanApplyAll(), "Apply is allowed once the file is ticked");
        await AnswerDialogsAsync(Sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(file) == proposed, "Apply writes the ticked file");
        await AnswerDialogsAsync(Sessions.Code.Review.UndoLastApplyCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(file) == original, "Undo restores it");
        await policy.SaveLocalAsync(ReviewPolicy.Default);
        Sessions.Code.Results.SetResult(string.Empty, [], ProjectA);
    }

    // AC-8 then AC-3: a Spec-mode Build review is pending. A Code-mode run that changes a file (and
    // claims T3) leaves it and the Test step alone. Then, with an unsaved edit and a running terminal
    // as well, Spec → Code → Spec keeps all three, and the flow is on the same step and spec.
    private async Task SpecReviewSurvivesAsync()
    {
        Section("AC-8");
        Mode.Set(WorkMode.Spec);
        var coordinator = App.GetService<IFlowCoordinator>();
        var specStore = App.GetService<IPromptResultStore>();
        var build = App.GetService<BuildStepViewModel>();
        var program = Path.Combine(ProjectA, "Program.cs");
        var programText = await File.ReadAllTextAsync(program);
        var specFolder = Path.Combine(ProjectA, "specs", "list-command");
        coordinator.GoTo(FlowStep.Implement);
        await FlowRenderSession.SettleAsync(12);
        specStore.SetResult("Prints Nothing to do.", [new ProposedFileChangeViewModel("Program.cs", programText.Replace("\"todo\"", "\"Nothing to do\"", StringComparison.Ordinal), programText)],
            ProjectA, completedTasks: ["T2"], target: new BuildTarget(specFolder, ["T2"]));
        await FlowRenderSession.SettleAsync(12);
        SetHasResult(build, true);
        Check(build.IsReview, "the Build step is reviewing a Spec-mode result");

        Mode.Set(WorkMode.Code);
        var list = Path.Combine(ProjectA, "TodoList.cs");
        var listText = await File.ReadAllTextAsync(list);
        var changed = listText.Replace("public sealed class", "public class", StringComparison.Ordinal);
        Sessions.Code.Results.SetResult("Unseals TodoList.", [new ProposedFileChangeViewModel("TodoList.cs", changed, listText)], ProjectA, completedTasks: ["T3"]);
        await FlowRenderSession.SettleAsync(12);
        await AnswerDialogsAsync(Sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null));
        Check(await File.ReadAllTextAsync(list) == changed, "the Code-mode run changed TodoList.cs");

        Mode.Set(WorkMode.Spec);
        coordinator.GoTo(FlowStep.Implement);
        await FlowRenderSession.SettleAsync(12);
        Check(build.IsReview && build.Review.Files.Select(f => f.FilePath).SequenceEqual(["Program.cs"]), "the Build step still shows the Spec-mode review of Program.cs");
        Check(specStore.CompletedTasks.SequenceEqual(["T2"]), "the Spec store still claims only T2");
        await ShotAsync("ac8-build-review-kept");
        coordinator.GoTo(FlowStep.Test);
        await FlowRenderSession.SettleAsync(12);
        var test = Shell.GetVisualDescendants().OfType<TestView>().FirstOrDefault()?.ViewModel;
        var claims = test?.Claims.Claims.Select(c => c.Id).ToList() ?? [];
        Check(test is not null && !claims.Contains("T3"), $"the Test step lists no task from the Code-mode run (lists: {string.Join(", ", claims)})");
        await ShotAsync("ac8-test-step");
        await AnswerDialogsAsync(Sessions.Code.Review.UndoLastApplyCommand.ExecuteAsync(null));
        Sessions.Code.Results.SetResult(string.Empty, [], ProjectA);

        Section("AC-3");
        coordinator.GoTo(FlowStep.Implement);
        await FlowRenderSession.SettleAsync(12);
        // Not Program.cs: the pending Build review proposes a change to it, so its tab shows that.
        Documents.OpenFile(list);
        await FlowRenderSession.SettleAsync(12);
        await EditAsync("// unsaved\n");
        await FlowRenderSession.SettleAsync(6);
        var tab = (Documents.Selected as FileDocument)?.Tab;
        Check(tab?.IsDirty == true, "TodoList.cs has an unsaved edit");
        var terminal = App.GetService<TerminalViewModel>();
        terminal.WorkingDirectoryPath = ProjectA;
        terminal.CommandText = "top";
        var running = terminal.RunCommandCommand.ExecuteAsync(null);
        await Task.Delay(1500);
        await FlowRenderSession.SettleAsync(6);
        Check(terminal.IsRunning, "the terminal is running top");
        Documents.SelectStep();
        var stepBefore = coordinator.CurrentStep;
        var specBefore = App.GetService<SpecStepViewModel>().SelectedSpec?.Name;

        Mode.Set(WorkMode.Code);
        await FlowRenderSession.SettleAsync(12);
        await ShotAsync("ac3-code-mode");
        Mode.Set(WorkMode.Spec);
        await FlowRenderSession.SettleAsync(12);
        Check(tab is { IsDirty: true } && tab.Content.Contains("// unsaved", StringComparison.Ordinal), "the unsaved edit is intact");
        Check(Documents.VisibleDocuments.OfType<FileDocument>().Any(d => d.Tab == tab), "TodoList.cs's tab is still open");
        Check(build.IsReview && build.Review.Files.Count == 1, "the Build review is intact");
        Check(terminal.IsRunning, "top is still running");
        Check(coordinator.CurrentStep == stepBefore, $"the flow is still on {stepBefore}");
        Check(App.GetService<SpecStepViewModel>().SelectedSpec?.Name == specBefore, $"the spec is still {specBefore}");
        await ShotAsync("ac3-spec-mode-again");

        terminal.CancelCommandCommand.Execute(null);
        await Task.WhenAny(running, Task.Delay(5000));
        tab?.RevertToDiskCommand.Execute(null);
        CloseFiles();
        specStore.SetResult(string.Empty, [], ProjectA);
        SetHasResult(build, false);
        coordinator.GoTo(FlowStep.Spec);
    }

    // AC-9: two prompts and one applied change, then Turn into a spec. The describe card holds both
    // prompts and the file, and nothing is drafted.
    private async Task TurnIntoSpecAsync()
    {
        Section("AC-9 (the agent stood in for)");
        Mode.Set(WorkMode.Code);
        var chat = Sessions.Code.Chat!;
        // A real run records its prompt when it starts (AgentChatLog.Watch); these stand in for two.
        chat.Prompts.Add("Add a --json flag to the list command");
        chat.Prompts.Add("Also print a count line at the end");
        var list = Path.Combine(ProjectA, "TodoList.cs");
        var listText = await File.ReadAllTextAsync(list);
        var changed = listText + "// json\n";
        Sessions.Code.Results.SetResult("Adds a marker.", [new ProposedFileChangeViewModel("TodoList.cs", changed, listText)], ProjectA);
        await FlowRenderSession.SettleAsync(12);
        await AnswerDialogsAsync(Sessions.Code.Review.ApplySelectedCommand.ExecuteAsync(null));
        Check(chat.ChangedFiles.Contains("TodoList.cs"), "the applied change is on the chat log");
        var specsBefore = Directory.GetDirectories(Path.Combine(ProjectA, "specs")).Length;
        var spec = App.GetService<SpecStepViewModel>();
        App.GetService<AssistantPanelViewModel>().TurnIntoSpecCommand.Execute(null);
        await FlowRenderSession.SettleAsync(12);
        Check(!Mode.IsCode, "Turn into a spec switches to Spec mode");
        Check(Documents.Selected is StepDocument, $"the Spec step's tab is in front ({Documents.Selected?.GetType().Name})");
        Check(spec.ShowDescribe, "the describe card is open");
        Check(spec.FeatureDescription.Contains("--json flag", StringComparison.Ordinal) && spec.FeatureDescription.Contains("count line", StringComparison.Ordinal), "both prompts are in the description");
        Check(spec.FeatureDescription.Contains("TodoList.cs", StringComparison.Ordinal), "the changed file is in the description");
        Check(spec.SpecName.Length > 0, $"a spec name is suggested ({spec.SpecName})");
        Check(!spec.IsDrafting && Directory.GetDirectories(Path.Combine(ProjectA, "specs")).Length == specsBefore, "nothing is drafted");
        Check(chat.Prompts.Count == 2, "the chat is left as it was");
        await ShotAsync("ac9-describe-card");
        spec.CancelNewSpecCommand.Execute(null);
        Mode.Set(WorkMode.Code);
        await AnswerDialogsAsync(Sessions.Code.Review.UndoLastApplyCommand.ExecuteAsync(null));
        Sessions.Code.Results.SetResult(string.Empty, [], ProjectA);
        chat.Prompts.Clear();
        Mode.Set(WorkMode.Spec);
        await SelectSpecAsync();
    }

    // AC-10: Edit code by hand on T2, edit and save Program.cs, Mark done.
    private async Task EditByHandAsync()
    {
        Section("AC-10");
        var bar = App.GetService<ManualTaskBarViewModel>();
        await bar.EditByHandCommand.ExecuteAsync("T2");
        await FlowRenderSession.SettleAsync(12);
        Check(Mode.IsCode, "Edit code by hand switches to Code mode");
        Check(Documents.Selected is FileDocument { Tab.FilePath: var path } && Path.GetFileName(path) == "Program.cs", "T2's file (Program.cs) opens");
        Check(Shell.FindDescendant<ManualTaskBar>("TaskBar") is { IsEffectivelyVisible: true } && bar.Title.StartsWith("Working on T2", StringComparison.Ordinal), $"the task bar shows ({bar.Title})");
        await EditAsync("// prints Nothing to do\n");
        await FlowRenderSession.SettleAsync(6);
        (Documents.Selected as FileDocument)?.Tab.SaveCommand.Execute(null);
        await FlowRenderSession.SettleAsync(12);
        bar.RefreshCount();
        Check(bar.ChangedCount == 1, $"the bar counts the saved file ({bar.ChangedCountText})");
        await ShotAsync("ac10-task-bar");
        var dialogs = await AnswerDialogsAsync(bar.MarkDoneCommand.ExecuteAsync(null));
        await FlowRenderSession.SettleAsync(12);
        var specFolder = Path.Combine(ProjectA, "specs", "list-command");
        var tasks = await File.ReadAllTextAsync(Path.Combine(specFolder, "tasks.md"));
        Check(tasks.Contains("- [x] T2", StringComparison.Ordinal), $"T2 is ticked in tasks.md (dialogs: {string.Join("; ", dialogs)})");
        Check(TraceFile.Read(specFolder).Any(e => e.TaskId == "T2" && e.Path == "Program.cs"), "trace.json lists Program.cs for T2");
        Check(!Mode.IsCode && App.GetService<IFlowCoordinator>().CurrentStep == FlowStep.Spec, "Paarde is back on the Spec step in Spec mode");
        await ShotAsync("ac10-marked-done");
        CloseFiles();
    }

    // AC-11 (first half) and AC-4 (first half): a hand edit on T3 survives two switches; A is left in
    // Code mode and B in Spec mode for the restart.
    private async Task StartHandEditAndRememberModesAsync()
    {
        Section("AC-11, before the restart");
        var bar = App.GetService<ManualTaskBarViewModel>();
        // A user takes a moment between Mark done and the next task. Without it, trace.json (just
        // written by Mark done, untracked) falls inside the snapshot's two-second clock slack and
        // counts as changed by T3.
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        await bar.EditByHandCommand.ExecuteAsync("T3");
        await FlowRenderSession.SettleAsync(12);
        Check(bar.IsVisible && bar.Title.StartsWith("Working on T3", StringComparison.Ordinal), "a hand edit on T3 is going");
        Mode.Set(WorkMode.Spec);
        Mode.Set(WorkMode.Code);
        await FlowRenderSession.SettleAsync(12);
        Check(bar.IsVisible, "the task bar is back after Spec → Code");
        Line($"  - changed since T3 started: {string.Join(", ", App.GetService<ManualTaskService>().GetChangedFiles().Select(f => f.Path))}");

        Section("AC-4, before the restart");
        CloseFiles();
        await OpenProjectAsync(ProjectB);
        Check(!Mode.IsCode, "B, never opened, starts in Spec mode");
        Mode.Set(WorkMode.Code);
        Mode.Set(WorkMode.Spec);
        await OpenProjectAsync(ProjectA);
        Check(Mode.IsCode, "A is in Code mode again");
        Check(bar.IsVisible, "A's task bar is back");
        await FlowRenderSession.SettleAsync(24);
    }

    private async Task AfterRestartAsync()
    {
        Section("AC-4 and AC-11, after the restart");
        var bar = App.GetService<ManualTaskBarViewModel>();
        await OpenProjectAsync(ProjectA);
        Check(Mode.IsCode, "A opens in Code mode");
        Check(bar.IsVisible && bar.Title.StartsWith("Working on T3", StringComparison.Ordinal), $"the task bar for T3 is still there ({bar.Title})");
        Line($"  - changed since T3 started: {string.Join(", ", App.GetService<ManualTaskService>().GetChangedFiles().Select(f => f.Path))}");
        await ShotAsync("restart-a-code");
        await OpenProjectAsync(ProjectB);
        Check(!Mode.IsCode, "B opens in Spec mode");
        Check(!bar.IsVisible, "no task bar in B");
        await OpenProjectAsync(ProjectA);
        Check(Mode.IsCode, "back in A: Code mode");
        Check(bar.IsVisible, "back in A: the task bar");

        await bar.StopCommand.ExecuteAsync(null);
        await FlowRenderSession.SettleAsync(12);
        var specFolder = Path.Combine(ProjectA, "specs", "list-command");
        Check(!bar.HasTask, "Stop ends the hand edit");
        Check((await File.ReadAllTextAsync(Path.Combine(specFolder, "tasks.md"))).Contains("- [ ] T3", StringComparison.Ordinal), "T3 is still open");
        Check(!TraceFile.Read(specFolder).Any(e => e.TaskId == "T3"), "Stop leaves no trace for T3");
        await ShotAsync("restart-stopped");
    }

    private async Task OpenProjectAsync(string folder)
    {
        App.GetService<IWorkingDirectoryContext>().SetCurrent(folder);
        await FlowRenderSession.SettleAsync(12);
        await App.GetService<ManualTaskService>().Loaded;
        await FlowRenderSession.SettleAsync(12);
    }

    private async Task SelectSpecAsync()
    {
        App.GetService<IFlowCoordinator>().GoTo(FlowStep.Spec);
        await FlowRenderSession.SettleAsync(12);
        var spec = App.GetService<SpecStepViewModel>();
        var source = App.GetService<IFlowSpecSource>();
        spec.SelectedSpec = spec.Specs.First(s => s.Name == "list-command");
        for (var i = 0; i < 100 && source.GetBuildContext() is not { Gate.CanBuild: true }; i++)
        {
            await Task.Delay(20);
        }
    }

    private CodeEditor? VisibleEditor() =>
        Shell.GetVisualDescendants().OfType<FileDocumentView>().FirstOrDefault(v => v.IsEffectivelyVisible)?
            .GetVisualDescendants().OfType<CodeEditor>().FirstOrDefault(e => e.IsEffectivelyVisible);

    // A click into the editor gives it focus, which makes it the active editor (the chips follow it).
    private async Task<CodeEditor?> FocusEditorAsync()
    {
        var editor = VisibleEditor();
        editor?.TextArea.Focus();
        await FlowRenderSession.SettleAsync(6);
        return editor;
    }

    // An edit at the top of the selected file tab. It goes in through the tab's content, which the
    // editor shows through its binding: an edit in the editor itself (typed or pasted) would ask the
    // real agent for ghost text.
    private async Task EditAsync(string text)
    {
        await FocusEditorAsync();
        if (Documents.Selected is FileDocument { Tab: { } tab })
        {
            tab.Content = text + tab.Content;
        }

        await FlowRenderSession.SettleAsync(6);
    }

    private void CloseFiles()
    {
        foreach (var file in Documents.Documents.OfType<FileDocument>().ToList())
        {
            Documents.CloseCommand.Execute(file);
        }
    }

    // A mouse click at the control's centre, through the window's input.
    private async Task ClickAsync(Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window) ?? default;
        Window.MouseDown(point, MouseButton.Left);
        Window.MouseUp(point, MouseButton.Left);
        await FlowRenderSession.SettleAsync(12);
    }

    private async Task KeyAsync(Key key, RawInputModifiers modifiers)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        await FlowRenderSession.SettleAsync(12);
    }

    // Waits for the work, answering each confirmation dialog it shows with its primary button the way
    // a user would; returns the dialogs' titles.
    private async Task<List<string>> AnswerDialogsAsync(Task work)
    {
        var titles = new List<string>();
        var answered = new HashSet<ContentDialog>();
        for (var i = 0; i < 300 && !work.IsCompleted; i++)
        {
            await FlowRenderSession.SettleAsync(1);
            if (Window.GetVisualDescendants().OfType<ContentDialog>().FirstOrDefault(answered.Add) is { } dialog)
            {
                titles.Add(dialog.Title?.ToString() ?? "");
                dialog.Hide(string.IsNullOrEmpty(dialog.PrimaryButtonText) ? ContentDialogResult.None : ContentDialogResult.Primary);
            }
        }

        await work;
        await FlowRenderSession.SettleAsync(6);
        return titles;
    }

    private async Task ShotAsync(string name)
    {
        await FlowRenderSession.SettleAsync(12);
        var shots = Path.Combine(_folder, "shots");
        Directory.CreateDirectory(shots);
        Window.CaptureRenderedFrame()?.Save(Path.Combine(shots, $"{(File.Exists(Path.Combine(_folder, "run1.done")) ? "r2" : "r1")}-{++_shot:00}-{name}.png"));
    }

    private void Section(string name)
    {
        BindingErrorsSoFar();
        _section = name;
        Line($"### {name}");
    }

    // Binding errors are reported under the section that raised them.
    private void BindingErrorsSoFar()
    {
        foreach (var error in session.BindingErrors.Distinct())
        {
            Check(false, $"binding error: {error}");
        }

        session.ClearBindingErrors();
    }

    private void Line(string text) => _report.Add(text);

    private void Check(bool ok, string what)
    {
        _report.Add($"- {(ok ? "✅" : "❌")} {what}");
        if (!ok)
        {
            _failures.Add(what);
        }
    }

    private static void SetHasResult(BuildStepViewModel build, bool value)
    {
        typeof(BuildStepViewModel).GetField("_hasResult", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(build, value);
        typeof(BuildStepViewModel).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(build, null);
    }
}
