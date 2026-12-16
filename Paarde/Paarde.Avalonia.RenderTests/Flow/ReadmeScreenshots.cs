using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Core.Flow;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/passenger-style-shell T19 (R10.5): retakes the README screenshots in docs/images. Off unless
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
        spec.Workspace!.SelectedPhase = spec.Workspace[SpecPhase.Requirements];
        await Shot("spec-requirements");
        spec.Workspace!.SelectedPhase = spec.Workspace[SpecPhase.Tasks];
        await Shot("spec-tasks");

        coordinator.GoTo(FlowStep.Implement);
        await Shot("build");

        // Test: two passing checks, and the agent's claim to have finished T3 and T4.
        coordinator.GoTo(FlowStep.Test);
        await FlowRenderSession.SettleAsync(12);
        var test = shell.GetVisualDescendants().OfType<TestView>().First().ViewModel;
        test.SetupBuildCommand = "true";
        test.SetupTestCommand = "true";
        await test.SaveChecksCommand.ExecuteAsync(null);
        test.Claims.Load(["T3", "T4"]);
        await Shot("test");

        // Save: the change to Program.cs, waiting to be committed.
        coordinator.GoTo(FlowStep.Git);
        await Shot("save");
    });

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
                - [ ] T3 Add `export <file>` command writing the header and rows _(R1.1, R1.2)_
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
