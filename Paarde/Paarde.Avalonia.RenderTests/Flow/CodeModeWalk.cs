using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Workbench;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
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

        var switchTime = TimeSpan.Zero;
        await Checkpoint("Code mode, start page", () =>
        {
            // NFR-2: the switch itself and the layout pass after it.
            var clock = Stopwatch.StartNew();
            mode.Set(WorkMode.Code);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            switchTime = clock.Elapsed;
        }, () =>
        {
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
    }
}
