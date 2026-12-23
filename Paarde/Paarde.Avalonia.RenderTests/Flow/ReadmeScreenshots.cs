using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.Review;
using Paarde.Core.Specs;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/tool-window-shell T19 (R10.5): retakes the README screenshots in docs/images. Off unless
// PAARDE_README_SHOTS names a folder, so it never runs in the normal render pass. Run it alone:
//   PAARDE_README_SHOTS=<folder> dotnet test Paarde.Avalonia.RenderTests --filter "FullyQualifiedName~ReadmeScreenshots"
// The demo project is a folder named todo-cli with one approved spec (csv-export). There is no
// Project-step shot on purpose: that page shows the full folder path, which names the user.
[Collection("Flow render")]
public class ReadmeScreenshots(FlowRenderSession session)
{
    [Fact]
    public Task RetakeReadmeImages() => session.RunAsync(async () =>
    {
        var output = Environment.GetEnvironmentVariable("PAARDE_README_SHOTS");
        if (string.IsNullOrEmpty(output))
        {
            return;
        }

        Directory.CreateDirectory(output);
        var project = Path.Combine(Path.GetTempPath(), "paarde-readme-" + Guid.NewGuid().ToString("N"), "todo-cli");
        WriteDemoProject(project);

        await session.StartShellAsync();
        var shell = session.Shell;
        var window = (Window)TopLevel.GetTopLevel(shell)!;
        var coordinator = App.GetService<IFlowCoordinator>();
        var layout = App.GetService<WorkbenchLayoutViewModel>();
        App.GetService<IWorkingDirectoryContext>().SetCurrent(project);
        layout.Open(ToolWindowCatalog.Flow);
        await FlowRenderSession.SettleAsync(12);

        async Task Shot(string name)
        {
            await FlowRenderSession.SettleAsync(12);
            window.CaptureRenderedFrame()!.Save(Path.Combine(output, name + ".png"));
        }

        coordinator.GoTo(FlowStep.Spec);
        await FlowRenderSession.SettleAsync(12);
        var spec = App.GetService<SpecStepViewModel>();
        // Opening a project opens no spec by itself, so choose it the way the picker does.
        spec.SelectedSpec = spec.Specs.First(s => s.Name == "csv-export");
        for (var i = 0; i < 100 && spec.Workspace is null; i++)
        {
            await Task.Delay(20);
        }

        spec.Workspace!.SelectedPhase = spec.Workspace[SpecPhase.Requirements];
        await Shot("spec-requirements");
        spec.Workspace!.SelectedPhase = spec.Workspace[SpecPhase.Tasks];
        await Shot("spec-tasks");

        // specs/spec-closed-loop T29: the Check panel while editing requirements, with an error and
        // a warning to fix. Cancelled afterwards, so the approved file is left as it was.
        var requirements = spec.Workspace[SpecPhase.Requirements];
        spec.Workspace.SelectedPhase = requirements;
        requirements.EditCommand.Execute(null);
        requirements.EditText = requirements.EditText
            .Replace("- **R2.2** I/O errors", "- **R2.1** A read-only folder is reported.\n- **R2.2** I/O errors")
            .Replace("\n\n## Acceptance", "\n- **R2.3** Large exports should be fast.\n\n## Acceptance");
        await Task.Delay(SpecLintViewModel.Debounce + TimeSpan.FromMilliseconds(200));
        await FlowRenderSession.SettleAsync(12);
        shell.FindDescendant<Expander>("CheckPanel")?.BringIntoView();
        await Shot("spec-check");
        requirements.CancelEditCommand.Execute(null);

        // The Trace tab: T1's apply recorded in trace.json, and the quoting tests named for R1.3.
        var specFolder = spec.Workspace.Spec.FolderPath!;
        TraceFile.Write(specFolder,
        [
            new TraceEntry("T1", "CsvWriter.cs", 38, 0, DateTimeOffset.Now, "readme"),
            new TraceEntry("T2", "TodoCli.Tests/CsvWriterTests.cs", 41, 0, DateTimeOffset.Now, "readme"),
        ]);
        spec.Workspace.Reload();
        var trace = spec.Trace!;
        trace.RescanCommand.Execute(null);
        for (var i = 0; i < 100 && trace.IsScanning; i++)
        {
            await Task.Delay(20);
        }

        spec.Workspace.ShowTraceCommand.Execute(null);
        await FlowRenderSession.SettleAsync(12);
        if (trace.Rows.FirstOrDefault(r => r.Id == "R1.3") is { } quoted)
        {
            quoted.IsExpanded = true;
        }

        await Shot("spec-trace");
        spec.Workspace.SelectedPhase.SelectCommand.Execute(null);
        spec.Workspace.SelectedPhase = spec.Workspace[SpecPhase.Tasks];

        // A new spec: the feature described, and the three "How much planning?" choices.
        spec.NewSpecCommand.Execute(null);
        spec.FeatureDescription = "Let users import a CSV file back into their to-do list, skipping rows that are already there.";
        await Shot("spec-describe");
        spec.CancelNewSpecCommand.Execute(null);
        await FlowRenderSession.SettleAsync(12);
        if (spec.Workspace is { } workspace)
        {
            workspace.SelectedPhase = workspace[SpecPhase.Tasks];
        }

        coordinator.GoTo(FlowStep.Implement);
        await Shot("build");

        // Build, after the agent ran: its changes for T3 as a tutorial to review. The result is
        // set directly, so no agent runs; the step only shows a result its own run produced, so
        // it's marked as one (_hasResult) and the step refreshed.
        var results = App.GetService<IPromptResultStore>();
        var build = App.GetService<BuildStepViewModel>();
        results.SetResult(DemoTutorial, DemoChanges(project), project, completedTasks: ["T3"]);
        await FlowRenderSession.SettleAsync(12);
        SetHasResult(build, true);
        build.Review.SelectedFileListItem = build.Review.Files[0];
        await FlowRenderSession.SettleAsync(12);
        shell.ViewModel.Documents.SelectStep();
        await Shot("build-review");

        // The same changes with Settings ▸ Code review set to Required: a file ticked, one to go.
        var policy = App.GetService<IReviewPolicyProvider>();
        await policy.SaveLocalAsync(ReviewPolicy.Default with { Mode = ReviewMode.Required });
        await FlowRenderSession.SettleAsync(12);
        if (build.CodeReview is { } review)
        {
            review.CanApplyAll();
            await FlowRenderSession.SettleAsync(12);
            review.Items[0].IsReviewed = true;
        }

        shell.ViewModel.Documents.SelectStep();
        await Shot("code-review");
        await policy.SaveLocalAsync(ReviewPolicy.Default);
        results.SetResult(string.Empty, [], project);
        SetHasResult(build, false);
        foreach (var file in shell.ViewModel.Documents.Documents.OfType<FileDocument>().ToList())
        {
            shell.ViewModel.Documents.CloseCommand.Execute(file);
        }

        shell.ViewModel.Documents.SelectStep();

        // The workbench around the flow: the Project tool window beside the step. No file is
        // opened: a file's tab shows its full path.
        coordinator.GoTo(FlowStep.Spec);
        layout.Open(ToolWindowCatalog.Project);
        await Shot("project-files");
        layout.Open(ToolWindowCatalog.Flow);

        // Search (Ctrl+Shift+P): the command palette, filtered.
        var palette = shell.ViewModel.CommandPaletteViewModel;
        palette.OpenCommand.Execute(null);
        palette.Query = "go to";
        await Shot("command-palette");
        palette.CloseCommand.Execute(null);

        // Settings opens as a tab beside the step.
        App.GetService<INavigationService>().NavigateTo(typeof(SettingsViewModel).FullName!);
        await Shot("settings");
        shell.ViewModel.Documents.CloseCommand.Execute(shell.ViewModel.Documents.Selected);
        shell.ViewModel.Documents.SelectStep();

        // The dark theme, on the Spec step's task list.
        var themes = App.GetService<IThemeSelectorService>();
        var themeBefore = themes.Theme;
        await themes.SetThemeAsync(AppTheme.Dark);
        await Shot("dark");
        await themes.SetThemeAsync(themeBefore);

        // specs/code-mode T24 (AC-7): Code mode. Program.cs open with the agent's proposal in the
        // gutter and the Agent panel on Review. The editor's header shows the file's full path, which
        // holds the temp folder (and on some machines the username), so the shot shows it from the
        // project's parent instead.
        var mode = App.GetService<IWorkModeService>();
        var sessions = App.GetService<AgentSessions>();
        mode.Set(WorkMode.Code);
        var programFile = Path.Combine(project, "Program.cs");
        shell.ViewModel.Documents.OpenFile(programFile);
        sessions.Code.Chat?.Prompts.Add("Route todo export <file> to the export command");
        sessions.Code.Results.SetResult("Routes `todo export <file>` to `ExportCommand`.", [DemoChanges(project)[1]], project);
        await FlowRenderSession.SettleAsync(12);
        var parent = Path.GetDirectoryName(project)! + Path.DirectorySeparatorChar;
        foreach (var text in shell.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text?.Contains(parent, StringComparison.Ordinal) == true))
        {
            text.Text = text.Text!.Replace(parent, string.Empty, StringComparison.Ordinal);
        }

        await Shot("code-mode");
        sessions.Code.Results.SetResult(string.Empty, [], project);
        sessions.Code.Chat?.Prompts.Clear();
        foreach (var file in shell.ViewModel.Documents.Documents.OfType<FileDocument>().ToList())
        {
            shell.ViewModel.Documents.CloseCommand.Execute(file);
        }

        mode.Set(WorkMode.Spec);
        shell.ViewModel.Documents.SelectStep();

        // Test and Save last: Save drafts a commit message in the background, and Test's commands
        // would show in Settings. Test: two passing checks, and the agent's claim to have finished T3 and T4.
        coordinator.GoTo(FlowStep.Test);
        await FlowRenderSession.SettleAsync(12);
        var test = shell.GetVisualDescendants().OfType<TestView>().First().ViewModel;
        test.SetupBuildCommand = "true";
        test.SetupTestCommand = "true";
        await test.SaveChecksCommand.ExecuteAsync(null);
        test.Claims.Load(["T3", "T4"]);
        await Shot("test");

        // specs/spec-closed-loop T29: the Verify card. A canned agent stands in for the CLI, and
        // R2.1 is signed off by hand, so the card shows each kind of evidence.
        var verify = new VerifySpecViewModel(spec.Trace!, new CannedVerifyAgent(DemoVerdicts)) { CheckRun = test.LastCheckRun };
        await verify.AskAgentCommand.ExecuteAsync(null);
        var signOff = verify.Items.First(i => i.Id == "R2.1");
        signOff.NoteDraft = "Tried it: the second export stopped with a message.";
        signOff.SignOffCommand.Execute(null);
        var host = shell.FindDescendant<ContentControl>("VerifySpec")!;
        host.Content = verify;
        await FlowRenderSession.SettleAsync(12);
        host.BringIntoView();
        await Shot("verify");
        host.Content = test.Verify;

        // Save: the change to Program.cs, waiting to be committed.
        coordinator.GoTo(FlowStep.Git);
        await Shot("save");
    });

    private const string DemoVerdicts = """
        {"items":[
          {"id":"R1.1","verdict":"met","reason":"ExportCommand.Run writes every item.","references":["ExportCommand.cs:9"]},
          {"id":"R1.2","verdict":"met","reason":"The header is written before the rows.","references":["ExportCommand.cs:8"]},
          {"id":"R2.2","verdict":"not_met","reason":"Nothing catches IOException yet; that's T5.","references":[]}
        ]}
        """;

    private sealed class CannedVerifyAgent(string output) : IVerifyAgent
    {
        public Task<VerifyAgentResult> RunAsync(string prompt, string workingDirectory, string title, CancellationToken cancellationToken) =>
            Task.FromResult(new VerifyAgentResult(output, "readme-run"));
    }

    private static void SetHasResult(BuildStepViewModel build, bool value)
    {
        typeof(BuildStepViewModel).GetField("_hasResult", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(build, value);
        typeof(BuildStepViewModel).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(build, null);
    }

    private const string DemoTutorial =
        "Adds `todo export <file>`. It writes the `id,title,done` header, then one row per item " +
        "through the `CsvWriter` from T1, so titles with commas or quotes stay intact. Refusing to " +
        "overwrite (T4) and reporting I/O errors (T5) are left for their own tasks.";

    private static IReadOnlyList<ProposedFileChangeViewModel> DemoChanges(string project)
    {
        const string export = """
            namespace TodoCli;

            public static class ExportCommand
            {
                public static int Run(TodoList list, string path)
                {
                    using var writer = new StreamWriter(path);
                    writer.WriteLine("id,title,done");
                    foreach (var item in list.Items)
                    {
                        writer.WriteLine(CsvWriter.Row(item.Id.ToString(), item.Title, item.Done ? "true" : "false"));
                    }

                    return 0;
                }
            }

            """;
        const string header = "writer.WriteLine(\"id,title,done\");";
        const string rows = "foreach (var item in list.Items)";

        var original = File.ReadAllText(Path.Combine(project, "Program.cs"));
        const string dispatch = "if (args is [\"export\", var file])\n{\n    return ExportCommand.Run(TodoList.Load(), file);\n}\n";
        var program = dispatch + "\n" + original;

        return
        [
            new ProposedFileChangeViewModel("ExportCommand.cs", export)
            {
                Hunks =
                [
                    new ProposedHunk("Write the header row",
                        "R1.2 asks for a header first, so it's written before any items.",
                        header, HunkLocationResolver.Resolve(export, header)),
                    new ProposedHunk("One CSV row per item",
                        "`CsvWriter.Row` quotes each field as RFC 4180 says (R1.3), so commas and quotes in a title are safe.",
                        rows, HunkLocationResolver.Resolve(export, rows)),
                ],
            },
            new ProposedFileChangeViewModel("Program.cs", program, original)
            {
                Hunks =
                [
                    new ProposedHunk("Route `todo export <file>`",
                        "The command line `todo export out.csv` now runs the export (R1.1).",
                        dispatch, HunkLocationResolver.Resolve(program, dispatch)),
                ],
            },
        ];
    }

    private static void WriteDemoProject(string folder)
    {
        var specFolder = Path.Combine(folder, "specs", "csv-export");
        Directory.CreateDirectory(specFolder);
        File.WriteAllText(Path.Combine(folder, "README.md"), "# todo-cli\n\nA small to-do list for the terminal.\n");
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "Console.WriteLine(\"todo\");\n");

        var documents = new Dictionary<SpecPhase, string>
        {
            [SpecPhase.Requirements] = """
                # Requirements: CSV export

                Users can save their to-do list as a CSV file to open in a spreadsheet.

                ## R1 Export

                - **R1.1** `todo export <file>` writes every item to `<file>` as CSV.
                - **R1.2** The first row is a header: `id,title,done`.
                - **R1.3** Fields with commas, quotes or line breaks are quoted as RFC 4180 says.

                ## R2 Safety

                - **R2.1** An existing file is never overwritten unless `--force` is given.
                - **R2.2** I/O errors are reported on stderr and the command exits with code 2.

                ## Acceptance criteria

                - **AC-1** Exporting a list and opening the file in a spreadsheet shows every item.
                """,
            [SpecPhase.Design] = """
                # Design: CSV export

                A `CsvWriter` turns items into lines; the `export` command opens the file and
                hands it the list. Overwrite and error handling live in the command.
                """,
            [SpecPhase.Tasks] = """
                # Tasks: CSV export

                - [x] T1 Add `CsvWriter` with RFC 4180 escaping _(R1.3)_
                - [x] T2 Unit tests for quoting commas, quotes and newlines _(R1.3)_
                - [ ] T3 Add `export <file>` command writing the header and rows _(R1.1, R1.2, AC-1)_
                - [ ] T4 Refuse to overwrite without `--force` _(R2.1)_
                - [ ] T5 Report I/O errors on stderr with exit code 2 _(R2.2)_
                """,
        };

        var status = new SpecStatus { Kind = SpecKind.Full };
        var approvedAt = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        foreach (var (phase, text) in documents)
        {
            var content = text + "\n";
            File.WriteAllText(Path.Combine(specFolder, SpecFolder.FileNameFor(phase)), content);
            // Approved in order, a few minutes apart, so no phase looks out of date.
            approvedAt = approvedAt.AddMinutes(11);
            status.SetApproval(phase, new PhaseApproval(approvedAt, SpecContentHash.ComputeFor(phase, content)));
        }

        SpecStatusFile.Write(specFolder, status);

        // Tests named for the requirement they check, which the Trace tab and Verify pick up.
        Directory.CreateDirectory(Path.Combine(folder, "TodoCli.Tests"));
        File.WriteAllText(Path.Combine(folder, "TodoCli.Tests", "CsvWriterTests.cs"), """
            namespace TodoCli.Tests;

            public class CsvWriterTests
            {
                [Fact] public void R1_3_QuotesCommas() => Assert.Equal("\"a,b\"", CsvWriter.Field("a,b"));
                [Fact] public void R1_3_DoublesQuotes() => Assert.Equal("\"say \"\"hi\"\"\"", CsvWriter.Field("say \"hi\""));
            }
            """);

        // A repository with one commit, then the agent's change on top for the Save step.
        Git(folder, "init", "-q", "-b", "main");
        Git(folder, "add", "-A");
        Git(folder, "-c", "user.name=Demo", "-c", "user.email=demo@example.com", "commit", "-q", "-m", "Start todo-cli");
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "Console.WriteLine(\"todo\");\n// export <file> goes here\n");
    }

    private static void Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
    }
}
