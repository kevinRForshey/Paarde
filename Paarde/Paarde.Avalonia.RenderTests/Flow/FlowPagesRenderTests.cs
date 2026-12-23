using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Review;
using Paarde.Avalonia.Views.Workbench;
using Paarde.Core.Flow;
using Paarde.Core.Git;
using Paarde.Core.Readiness;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Planning;
using Paarde.Presentation.ViewModels.Readiness;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/sdd-workflow T31 (NFR-1, NFR-4): every flow page, in its main states, renders in the real
// shell with no binding errors. One walk, in order, because the session is shared and a project
// can't be closed again once it's open; each checkpoint is reported by name if it fails.
[Collection("Flow render")]
public partial class FlowPagesRenderTests(FlowRenderSession session)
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

        // specs/ease-of-use T14 (R1.1, R1.6): the Ready card, with stub probes so the result doesn't
        // depend on what's installed here. The app's own card is put back afterwards.
        var card = shell.FindDescendant<Border>("ReadyCard")!;
        var appReadiness = card.DataContext;
        ReadinessViewModel? ready = null;
        await Checkpoint("Project step, ready to go", () =>
        {
            ready = ReadyCard(new(ReadinessState.Ok, "Claude Code 2.1.332 found"));
            card.DataContext = ready;
            _ = ready.CheckAsync();
        }, () =>
        {
            Expect(card.IsVisible, "the Ready card");
            Expect(card.FindDescendant<TextBlock>("ReadySummary")?.Text == "Ready to go ✓", "\"Ready to go ✓\"");
            Expect(ready!.IsAllGood && !ready.ShowRows, "the rows collapsed");
        });

        await Checkpoint("Project step, agent missing", () =>
        {
            ready = ReadyCard(new(ReadinessState.Failed, "Claude Code wasn't found", "Install it, or choose where it is."));
            card.DataContext = ready;
            _ = ready.CheckAsync();
        }, () =>
        {
            Expect(card.FindDescendant<TextBlock>("ReadySummary")?.Text == "Ready to go?", "\"Ready to go?\"");
            Expect(ready!.IsBlocked, "the agent blocked");
            Expect(card.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, "Choose executable…")), "Choose executable…");
            Expect(card.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, "How to install")), "How to install");
        });
        card.DataContext = appReadiness;

        var spec = App.GetService<SpecStepViewModel>();
        // Opening a project opens no spec by itself: the step asks the user to choose one.
        await Checkpoint("Spec step, no spec chosen", () => coordinator.GoTo(FlowStep.Spec), () =>
        {
            Expect<SpecStepView>("the Spec page");
            Expect(spec.Workspace is null, "no spec open");
            Expect(spec.FlowInstruction == "Choose what to build.", $"'Choose what to build.', got '{spec.FlowInstruction}'");
        });

        spec.SelectedSpec = spec.Specs.First(s => s.Name == "todo");
        for (var i = 0; i < 100 && spec.Workspace is null; i++)
        {
            await Task.Delay(20);
        }

        await Checkpoint("Spec step, requirements", () => { }, () =>
        {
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
            // Three phases and, since spec-closed-loop T20, the Trace tab; none may be clipped.
            Expect(phases.Count == 4, $"three phase tabs and Trace, got {phases.Count}");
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

        // specs/ease-of-use T24a (R9.6): the locked Tasks phase still has Edit, and it opens the
        // Markdown in place.
        var tasksPhase = spec.Workspace!.SelectedPhase;
        await Checkpoint("Spec step, editing locked tasks", () =>
        {
            Expect(tasksPhase.IsTasks && tasksPhase.IsLocked, "the Tasks phase, locked");
            Expect(shell.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Content as string == "Edit"), "an Edit button");
            Expect(!shell.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Content as string == "Edit tasks"), "no Edit tasks button");
            tasksPhase.EditCommand.Execute(null);
        }, () =>
        {
            var box = shell.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(t => AutomationProperties.GetName(t) == "Tasks (Markdown)");
            Expect(box is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, IsReadOnly: false } && box.Text?.Contains("- [") == true,
                "an editable Tasks (Markdown) box with the task list");
        });
        tasksPhase.CancelEditCommand.Execute(null);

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

        // specs/spec-closed-loop T6 (R1.1, R1.2, R1.8): the Check panel under the editor, the error
        // marker on the status chip, and a finding's line link moving the editor's caret.
        await Checkpoint("Spec step, check finds an error", () =>
        {
            spec.Workspace!.SelectedPhase = requirements;
            requirements.EditCommand.Execute(null);
            requirements.EditText = "# Requirements\n\n- **R1.1** Users can add a todo.\n- **R1.1** Again.\n";
            requirements.Lint.CheckNow(requirements.EditText, null);
        }, () =>
        {
            Expect(shell.FindDescendant<Expander>("CheckPanel") is { IsEffectivelyVisible: true, IsExpanded: true }, "the Check panel, open");
            Expect(shell.FindDescendant<Border>("LintErrorChip")?.IsEffectivelyVisible == true, "the error marker on the status chip");
            Expect(requirements.Lint.Summary.StartsWith("1 error"), $"'1 error…', got '{requirements.Lint.Summary}'");
            Expect(shell.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Classes.Contains("lint-row")
                && AutomationProperties.GetName(b)?.StartsWith("Error, Line 4:") == true), "a finding row for line 4");
        });

        await Checkpoint("Spec step, go to a finding", () =>
            requirements.Lint.GoToCommand.Execute(requirements.Lint.Findings.First(f => f.IsError)), () =>
        {
            var box = shell.FindDescendant<TextBox>("PhaseEditor");
            Expect(box?.SelectedText == "- **R1.1** Again.", $"line 4 selected, got '{box?.SelectedText}'");
        });
        requirements.CancelEditCommand.Execute(null);

        // specs/spec-closed-loop T13 (R3.4, NFR-6): the Impact dialog over the shell, its old → new
        // text, ticked task checkboxes that Tab reaches, and the primary button following the ticks.
        var impactTasks = Paarde.Core.SpecTodo.SpecParser.Parse("- [x] T1 Show the rows _(R1.1)_\n- [x] T2 Export _(R2.1)_\n");
        var impactReq = RequirementIndex.Parse("- **R1.1** Show ten rows at a time.\n- **R1.3** Filter the rows.\n");
        var impactChanges = RequirementDiff.Compare(
            new Dictionary<string, string> { ["R1.1"] = "x", ["R2.1"] = "y" },
            new Dictionary<string, string> { ["R1.1"] = "Show the rows.", ["R2.1"] = "Export to CSV." },
            impactReq);
        var impactReport = TraceabilityReport.Build(impactReq, impactTasks);
        var impact = new ChangeImpactViewModel(impactChanges, RequirementDiff.AffectedTasks(impactChanges, impactReport),
            TaskIdAssigner.Assign(impactTasks), impactReport.Uncovered, new DateOnly(2026, 12, 18));
        var impactDialog = Paarde.Avalonia.Services.ChangeImpactDialog.Create(impact);
        await Checkpoint("Spec step, change impact dialog", () => _ = impactDialog.ShowAsync(window), () =>
        {
            var view = window.GetVisualDescendants().OfType<ChangeImpactView>().FirstOrDefault();
            Expect(view is { IsEffectivelyVisible: true }, "the Impact dialog's body");
            var boxes = view?.GetVisualDescendants().OfType<CheckBox>().ToList() ?? [];
            Expect(boxes.Count == 2 && boxes.All(b => b is { IsChecked: true, Focusable: true, IsTabStop: true }), $"two ticked, focusable task boxes, got {boxes.Count}");
            Expect(impact.Changes.Select(c => c.KindText).SequenceEqual(["Changed", "New", "Removed"]), "changed, new and removed rows");
            Expect(impact.HasNotPlanned, "R1.3 not planned yet");
            boxes.FirstOrDefault()?.Focus();
            if (boxes.Count > 0)
            {
                boxes[0].IsChecked = false;
            }

            Expect(impactDialog.PrimaryButtonText == "Reopen 1 task and approve", $"the button follows the ticks, got '{impactDialog.PrimaryButtonText}'");
        });
        impactDialog.Hide();
        await FlowRenderSession.SettleAsync();

        // specs/spec-closed-loop T20 (R2.7, R2.8, NFR-6, NFR-7): the Trace tab beside the phases, a
        // recorded apply and a code and a test mention, and an expanded row with its locations.
        var trace = spec.Trace!;
        var specFolder = spec.Workspace!.Spec.FolderPath!;
        var projectRoot = spec.Workspace.ProjectFolder!;
        var traceFiles = new[] { Path.Combine(projectRoot, "src", "TodoList.cs"), Path.Combine(projectRoot, "Todo.Tests", "TodoListTests.cs") };
        Directory.CreateDirectory(Path.GetDirectoryName(traceFiles[0])!);
        Directory.CreateDirectory(Path.GetDirectoryName(traceFiles[1])!);
        File.WriteAllText(traceFiles[0], "// T1: the add command\nclass TodoList { }\n");
        File.WriteAllText(traceFiles[1], "class TodoListTests { void R1_1_AddsATodo() { } }\n");
        TraceFile.Write(specFolder, [new TraceEntry("T1", "src/TodoList.cs", 12, 0, DateTimeOffset.Now, "render")]);
        spec.Workspace.Reload();
        trace.RescanCommand.Execute(null);
        for (var i = 0; i < 100 && trace.IsScanning; i++)
        {
            await Task.Delay(20);
        }

        await Checkpoint("Spec step, trace", () =>
        {
            spec.Workspace!.ShowTraceCommand.Execute(null);
            trace.Rows[0].IsExpanded = true;
        }, () =>
        {
            Expect(shell.FindDescendant<TraceView>("TraceView") is { IsEffectivelyVisible: true }, "the Trace view");
            Expect(shell.FindDescendant<Button>("TraceTab")?.Classes.Contains("selected") == true, "the Trace tab selected");
            Expect(!spec.Workspace!.SelectedPhase.IsSelected, "no phase tab selected");
            Expect(trace.Rows.Select(r => r.Id).SequenceEqual(["R1.1"]), $"one row for R1.1, got {string.Join(", ", trace.Rows.Select(r => r.Id))}");
            var row = trace.Rows.FirstOrDefault();
            Expect(row is { TasksText: "0 / 1", FilesText: "1 file", TestsText: "1 test", HasCode: true },
                $"R1.1's tasks, file, code and test, got '{row?.TasksText}', '{row?.FilesText}', '{row?.TestsText}', code {row?.HasCode}");
            Expect(shell.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Classes.Contains("trace-link")
                && AutomationProperties.GetName(b) == "Open src/TodoList.cs, +12 −0 · T1"), "the applied file's link");
            Expect(trace.Filters.Select(f => f.Label).SequenceEqual(["All (1)", "No tasks (0)", "No tests (0)", "Changed (0)"]),
                $"filter counts, got {string.Join(", ", trace.Filters.Select(f => f.Label))}");
        });

        await Checkpoint("Spec step, back from trace", () => spec.Workspace!.SelectedPhase.SelectCommand.Execute(null), () =>
        {
            Expect(!spec.Workspace!.IsTraceShown, "the phase shown again");
            Expect(spec.Workspace.SelectedPhase.IsSelected, "its tab selected");
        });
        TraceFile.Write(specFolder, []);
        File.Delete(traceFiles[0]);
        Directory.Delete(Path.GetDirectoryName(traceFiles[1])!, recursive: true);
        spec.Workspace!.Reload();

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

        // specs/ease-of-use T17 (R2.1, R2.5, R2.6): one card, three planning options with the
        // suggestion chipped and selected, the footer following it, and no separate Quick prompt.
        await FlowRenderSession.SettleAsync(15);
        await Checkpoint("Spec step, planning choice", () => { }, () =>
        {
            var options = PlanningButtons(shell);
            Expect(options.Count == 3, $"three planning options, got {options.Count}");
            Expect(spec.SelectedPlanning == PlanningLevel.TaskList && spec.SuggestedPlanning == PlanningLevel.TaskList,
                $"Task list suggested and selected, got {spec.SuggestedPlanning}/{spec.SelectedPlanning}");
            Expect(options.Count(b => b.Classes.Contains("selected")) == 1, "exactly one option selected");
            Expect(spec.FlowPrimaryLabel == "Draft tasks →", $"footer 'Draft tasks →', got '{spec.FlowPrimaryLabel}'");
            Expect(shell.FindDescendant<HyperlinkButton>("WriteItYourself")?.IsEffectivelyVisible == true, "the write-it-yourself link");
            Expect(!shell.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Content as string == "Quick prompt"),
                "no Quick prompt button");
            Expect(options.Count == 3 && options.Select(b => Math.Round(b.TranslatePoint(default, shell)?.X ?? -1)).Distinct().Count() == 3, "options side by side at 1400 px");
        });
        await Checkpoint("Spec step, planning choice at 800 px", () => window.Width = 800, () =>
        {
            var options = PlanningButtons(shell);
            Expect(options.Count == 3 && options.Select(b => Math.Round(b.TranslatePoint(default, shell)?.X ?? -1)).Distinct().Count() == 1, "options stacked at 800 px");
        });
        window.Width = 1400;

        // specs/quick-run T10 (R7.1): the quick card's box is empty and editable while a prompt is
        // being worked on, which shows above the progress. Driven by setting RunPrompt directly.
        var quick = spec.QuickRun!;
        await Checkpoint("Spec step, quick card working", () =>
        {
            quick.OpenCommand.Execute(null);
            quick.RunPrompt = "Fix the typo in the --help text";
        }, () =>
        {
            var box = shell.GetVisualDescendants().OfType<TextBox>().SingleOrDefault(t => AutomationProperties.GetName(t) == "Quick prompt");
            Expect(box is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && string.IsNullOrEmpty(box.Text), "an empty, enabled Quick prompt box");
            Expect(shell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == quick.RunPrompt), "the Working on line");
        });
        quick.ResetCommand.Execute(null);
        quick.CloseCommand.Execute(null);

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

        // specs/ease-of-use T20 (R6.1): while the agent runs, one line says what it's doing; the raw
        // output is behind Show output. Driven by setting the run state directly (no real agent).
        var buildStep = App.GetService<BuildStepViewModel>();
        var phaseBefore = buildStep.Phase;
        IDisposable? thinking = null;
        await Checkpoint("Build step, agent running", () =>
        {
            // The status bar's spinner (IBackgroundActivity), as ActivityTrackingRunner sets it.
            thinking = App.GetService<IBackgroundActivity>().Begin(ActivityTrackingRunner.ThinkingText);
            buildStep.Phase = BuildPhase.Running;
            buildStep.Prompt.IsRunning = true;
            var folder = buildStep.Prompt.WorkingDirectoryPath;
            buildStep.Prompt.ToolActivityLog.Add($"Reading `{folder}/README.md`");
            buildStep.Prompt.ToolActivityLog.Add($"Editing `{folder}/src/a.cs`");
            buildStep.Prompt.ToolActivityLog.Add($"Editing `{folder}/src/b.cs`");
        }, () =>
        {
            var status = session.Shell.FindDescendant<AgentRunStatusControl>("RunStatus");
            Expect(status is { IsEffectivelyVisible: true }, "the run status on the Build step");
            var activity = status?.FindDescendant<TextBlock>("Activity");
            Expect(activity is { IsEffectivelyVisible: true, Text: "Editing 2 files" }, $"activity 'Editing 2 files', got '{activity?.Text}'");
            Expect(status?.FindDescendant<TextBox>("Output") is { IsVisible: false }, "the raw output hidden");
            var busy = session.Shell.FindDescendant<TextBlock>("BusyText");
            Expect(busy is { IsEffectivelyVisible: true, Text: ActivityTrackingRunner.ThinkingText }, $"the status bar's spinner says Claude is thinking, got '{busy?.Text}'");
        });
        thinking?.Dispose();
        buildStep.Prompt.IsRunning = false;
        buildStep.Prompt.ToolActivityLog.Clear();
        buildStep.Phase = phaseBefore;

        // specs/ease-of-use T19 (R5.2, R5.3): the test project is just a README, so the step says it
        // doesn't recognize it, offers Skip checks, and shows no run strip.
        await Checkpoint("Test step", () => coordinator.GoTo(FlowStep.Test), () =>
        {
            Expect<TestView>("the Test page");
            var test = App.GetService<TestViewModel>();
            Expect(test.FlowPrimaryLabel == "Skip checks →", $"footer 'Skip checks →', got '{test.FlowPrimaryLabel}'");
            Expect(shell.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == TestViewModel.UnrecognizedText),
                "the unrecognized-project text");
        });
        await VerifyCheckpointsAsync(spec, window);
        await Checkpoint("Save step", () => coordinator.GoTo(FlowStep.Git), () => Expect<GitView>("the Save page"));

        // specs/tool-window-shell R5.2: the Flow tool window lists the five steps.
        await Checkpoint("Flow tool window", () => App.GetService<WorkbenchLayoutViewModel>().Open(ToolWindowCatalog.Flow), () =>
        {
            var flow = shell.GetVisualDescendants().OfType<FlowToolWindow>().FirstOrDefault();
            Expect(flow is { IsEffectivelyVisible: true }, "the Flow tool window");
            var steps = App.GetService<FlowTreeViewModel>().Nodes.Count;
            Expect(steps == 5, $"five steps in the Flow tree, got {steps}");
        });

        // specs/ease-of-use T22 (R7.1-R7.3): Basic sections first, Advanced closed; a search
        // filters sections and opens Advanced when the match is in there.
        // SettingsViewModel is transient: drive the page's own instance.
        SettingsViewModel Settings() => session.Shell.GetVisualDescendants().OfType<SettingsView>().First().ViewModel;
        await Checkpoint("Settings, basic first", () => App.GetService<INavigationService>().NavigateTo(typeof(SettingsViewModel).FullName!), () =>
        {
            var view = session.Shell.GetVisualDescendants().OfType<SettingsView>().FirstOrDefault();
            Expect(view is { IsEffectivelyVisible: true }, "the Settings page");
            Expect(view?.FindDescendant<StackPanel>("AgentSection") is { IsEffectivelyVisible: true }, "the Agent section shown");
            Expect(view?.FindDescendant<Expander>("Advanced") is { IsExpanded: false }, "Advanced closed");
        });
        // The page is taller than the window: it must scroll down to the code review options.
        await Checkpoint("Settings, scrolled to the end", () =>
            session.Shell.GetVisualDescendants().OfType<SettingsView>().First().FindDescendant<ScrollViewer>("PageScroller")?.ScrollToEnd(), () =>
        {
            var scroller = session.Shell.GetVisualDescendants().OfType<SettingsView>().First().FindDescendant<ScrollViewer>("PageScroller");
            Expect(scroller is { Offset.Y: > 0 }, "the Settings page scrolled");
        });
        await Checkpoint("Settings, search", () =>
        {
            session.Shell.GetVisualDescendants().OfType<SettingsView>().First().FindDescendant<ScrollViewer>("PageScroller")?.ScrollToHome();
            Settings().SearchText = "api key";
        }, () =>
        {
            var view = session.Shell.GetVisualDescendants().OfType<SettingsView>().First();
            Expect(view.FindDescendant<Expander>("Advanced") is { IsExpanded: true }, "Advanced opened for the match");
            Expect(view.FindDescendant<StackPanel>("AnthropicApiSection") is { IsVisible: true }, "the Anthropic API section shown");
            Expect(view.FindDescendant<StackPanel>("ThemeSection") is { IsVisible: false }, "the Theme section hidden");
            Expect(view.FindDescendant<StackPanel>("HeadroomSection") is { IsVisible: false }, "the Headroom section hidden");
        });
        await Checkpoint("Settings, search cleared", () => Settings().SearchText = string.Empty, () =>
        {
            var view = session.Shell.GetVisualDescendants().OfType<SettingsView>().First();
            Expect(view.FindDescendant<Expander>("Advanced") is { IsExpanded: false }, "Advanced back to closed");
            Expect(view.FindDescendant<StackPanel>("ThemeSection") is { IsVisible: true }, "every section back");
        });

        // specs/tool-window-shell T17: the whole shell, every step, both themes, every width.
        // Last in the walk, because it leaves the window resized.
        await SweepWorkbenchAsync();

        // specs/code-mode T24: the same shell in Code mode, and back.
        await WalkCodeModeAsync();

        Assert.True(_failures.Count == 0, string.Join(Environment.NewLine, _failures));
    });

    private static ReadinessViewModel ReadyCard(ReadinessResult agent) => new(
        App.GetService<IFlowCoordinator>(),
        [
            new StubProbe(ReadinessCheckKind.Agent, agent),
            new StubProbe(ReadinessCheckKind.SignedIn, new(ReadinessState.Ok, "Signed in (claude.ai)")),
            new StubProbe(ReadinessCheckKind.Git, new(ReadinessState.Warning, "Not a git repository yet")),
            new StubProbe(ReadinessCheckKind.Checks, new(ReadinessState.Ok, "Will run dotnet build · dotnet test (detected)")),
        ],
        App.GetService<ILocalSettingsService>(),
        App.GetService<ISecureStorageService>(),
        App.GetService<IFilePickerService>(),
        App.GetService<IGitService>(),
        App.GetService<INavigationService>());

    private sealed class StubProbe(ReadinessCheckKind kind, ReadinessResult result) : IReadinessProbe
    {
        public ReadinessCheckKind Kind => kind;

        public Task<ReadinessResult> CheckAsync(ReadinessContext context, CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private static List<Button> PlanningButtons(Control shell) => shell.GetVisualDescendants().OfType<Button>()
        .Where(b => b.Classes.Contains("planning-option") && b.IsEffectivelyVisible).ToList();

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
