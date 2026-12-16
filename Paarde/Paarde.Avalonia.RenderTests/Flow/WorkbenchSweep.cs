using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Paarde.Avalonia.Views;
using Paarde.Avalonia.Views.Workbench;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.RenderTests.Flow;

// specs/passenger-style-shell T17 (R10.2, R10.4): the whole workbench - Flow tool window and bottom
// panel open - on each of the five steps in light and dark, then at the three toolbar densities and
// at 1024×700. Every checkpoint asserts that the toolbar and status bar groups get their full width
// without running into each other, and that the step's primary action is on screen.
public partial class FlowPagesRenderTests
{
    private static readonly FlowStep[] Steps = [FlowStep.Folder, FlowStep.Spec, FlowStep.Implement, FlowStep.Test, FlowStep.Git];

    private async Task SweepWorkbenchAsync()
    {
        var shell = session.Shell;
        var window = (Window)TopLevel.GetTopLevel(shell)!;
        var coordinator = App.GetService<IFlowCoordinator>();
        var themes = App.GetService<IThemeSelectorService>();
        var layout = shell.ViewModel.Layout;
        var themeBefore = themes.Theme;

        // The walk leaves Settings open in a tab; the sweep looks at the step tab.
        shell.ViewModel.Documents.SelectStep();
        layout.Open(ToolWindowCatalog.Flow);
        layout.Open(ToolWindowCatalog.Problems);

        foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
        {
            await themes.SetThemeAsync(theme);
            foreach (var step in Steps)
            {
                await Checkpoint($"Shell, {theme}, {FlowNames.Step(step)}", () => coordinator.GoTo(step), () =>
                {
                    Expect(shell.ViewModel.Documents.IsStepSelected, "the step tab selected");
                    Expect(shell.GetVisualDescendants().OfType<FlowToolWindow>().Any(v => v.IsEffectivelyVisible), "the Flow tool window");
                    Expect(shell.FindDescendant<BottomPanel>("Bottom") is { IsEffectivelyVisible: true }, "the bottom panel");
                    ExpectShellFits(window);
                });
            }
        }

        await themes.SetThemeAsync(themeBefore);
        coordinator.GoTo(FlowStep.Spec);

        // T20: the Project tool window shows the project's files. T21: a file chosen there opens as
        // a centre tab of its own, with where it is above its editor.
        var tree = App.GetService<ExplorerTreeViewModel>();
        await Checkpoint("Shell, Project tool window", () => layout.Open(ToolWindowCatalog.Project), () =>
        {
            var window = shell.GetVisualDescendants().OfType<ProjectToolWindow>().FirstOrDefault(v => v.IsEffectivelyVisible);
            Expect(window is not null, "the Project tool window");
            Expect(window?.FindDescendant<TextBlock>("ProjectNameText")?.Text == Path.GetFileName(session.ProjectFolder), "the project's folder name");
            Expect(window?.GetVisualDescendants().OfType<TreeViewItem>().Any(i => i.IsEffectivelyVisible) == true, "the project's files");
            ExpectShellFits(window!.FindAncestorOfType<Window>()!);
        });

        var file = tree.Root!.Children.First(n => !n.IsDirectory);
        await Checkpoint("Shell, file opened from Project", () => shell.ViewModel.Documents.OpenFile(file.FullPath), () =>
        {
            var selected = shell.ViewModel.Documents.Selected;
            Expect(selected is FileDocument { Tab.FilePath: var path } && path == file.FullPath, $"{file.Name}'s tab selected, got {selected.Title}");
            Expect(selected.Title == file.Name, $"the tab titled {file.Name}, got {selected.Title}");
            var view = shell.GetVisualDescendants().OfType<FileDocumentView>().FirstOrDefault(v => v.IsEffectivelyVisible);
            Expect(view is not null, "the file's editor");
            var breadcrumb = view?.FindDescendant<TextBlock>("FileBreadcrumbText")?.Text;
            Expect(breadcrumb == $"{Path.GetFileName(session.ProjectFolder)} › {file.Name}", $"the file's breadcrumb, got {breadcrumb}");
            ExpectShellFits(window);
        });

        // T21 follow-up: a pinned file split right shows beside the step tab, with a pin on its tab.
        var opened = (FileDocument)shell.ViewModel.Documents.Selected;
        await Checkpoint("Shell, file pinned and split right", () =>
        {
            opened.Tab.TogglePinCommand.Execute(null);
            opened.Tab.RequestSplitRightCommand.Execute(null);
        }, () =>
        {
            Expect(shell.ViewModel.Documents.HasSplit && shell.ViewModel.Documents.IsStepSelected, "the step tab left, the file right");
            var split = shell.FindDescendant<ListBox>("SplitTabsList");
            Expect(split?.IsEffectivelyVisible == true && split.Bounds.Width > 0, "the right group's tabs");
            Expect(split?.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "UnpinButton" && b.IsEffectivelyVisible) == true, "the pinned tab's pin");
            var editor = shell.GetVisualDescendants().OfType<FileDocumentView>().FirstOrDefault(v => v.IsEffectivelyVisible);
            Expect(editor is not null && editor.Bounds.Width > 0, "the file's editor in the right group");
            Expect(shell.GetVisualDescendants().OfType<StepDocumentView>().Any(v => v.IsEffectivelyVisible), "the step beside it");
            ExpectShellFits(window);
        });
        opened.Tab.RequestMoveLeftCommand.Execute(null);
        opened.Tab.TogglePinCommand.Execute(null);
        Expect(!shell.ViewModel.Documents.HasSplit, "the split closed");

        // The file's tab is closed again, so the walks that follow start without it.
        shell.ViewModel.Documents.CloseCommand.Execute(shell.ViewModel.Documents.Selected);
        Expect(!shell.ViewModel.Documents.Documents.OfType<FileDocument>().Any(), "the file's tab closed");
        shell.ViewModel.Documents.SelectStep();
        layout.Open(ToolWindowCatalog.Flow);

        // R1.6: the toolbar sheds the run configuration, then names, as the window narrows.
        foreach (var (width, density) in new[] { (1400.0, ToolbarDensity.Full), (1200.0, ToolbarDensity.Compact), (1000.0, ToolbarDensity.Minimal) })
        {
            await Checkpoint($"Shell, {width:0} px wide", () => window.Width = width, () =>
            {
                Expect(shell.ViewModel.Toolbar.Density == density, $"{density} toolbar, got {shell.ViewModel.Toolbar.Density}");
                ExpectShellFits(window);
            });
        }

        // R10.4: the smallest supported window, with both panels still open.
        await Checkpoint("Shell, 1024×700", () =>
        {
            window.Width = 1024;
            window.Height = 700;
        }, () => ExpectShellFits(window));

        window.Width = 1400;
        window.Height = 900;
    }

    private void ExpectShellFits(Window window)
    {
        var shell = session.Shell;
        var screen = new Rect(window.ClientSize);

        Control Named(string name) => shell.FindDescendant<Control>(name)
            ?? throw new InvalidOperationException($"No control named {name} in the shell.");

        // R1.6: the three toolbar groups, left to right, none squeezed, all on screen.
        var start = Named("ToolbarStart");
        var centre = Named("ToolbarCentre");
        var end = Named("ToolbarEnd");
        ExpectWhole(start, "the toolbar's project group");
        ExpectWhole(centre, "the toolbar's stepper");
        ExpectWhole(end, "the toolbar's run group");
        ExpectBefore(start, centre, window, "the project group clear of the stepper");
        ExpectBefore(centre, end, window, "the stepper clear of the run group");
        ExpectInside(end, screen, window, "the run group on screen");

        // R7: the status bar's two ends.
        var statusStart = Named("StatusStart");
        var statusEnd = Named("StatusEnd");
        ExpectWhole(statusStart, "the status bar's location");
        ExpectWhole(statusEnd, "the status bar's facts");
        ExpectBefore(statusStart, statusEnd, window, "the location clear of the facts");
        ExpectInside(statusEnd, screen, window, "the status bar's facts on screen");

        ExpectNoGridOverlap(Named("CentreHost"), window);

        // R10.4: the step's primary action is whole, in the centre area and on screen. It's on the
        // step tab, so it's only checked while that tab is in front (T21: a file tab can be).
        var primary = shell.FindDescendant<Button>("FlowPrimaryButton");
        if (shell.ViewModel.FlowFooter.HasPrimary && shell.ViewModel.Documents.IsStepSelected)
        {
            Expect(primary is { IsEffectivelyVisible: true }, "the primary action shown");
            if (primary is not null)
            {
                ExpectWhole(primary, "the primary action");
                ExpectInside(primary, Bounds(Named("CentreHost"), window), window, "the primary action in the centre area");
                ExpectInside(primary, screen, window, "the primary action on screen");
                if (shell.FindDescendant<Button>("FlowBackButton") is { IsEffectivelyVisible: true } back)
                {
                    ExpectBefore(back, primary, window, "Back clear of the primary action");
                }
            }
        }
    }

    // R10.4: in every grid the step page shows, cells side by side in one row don't run into each
    // other (one-cell children only; a span may overlap on purpose).
    private void ExpectNoGridOverlap(Control area, Visual root)
    {
        foreach (var grid in area.GetVisualDescendants().OfType<Grid>().Where(g => g.IsEffectivelyVisible && g.ColumnDefinitions.Count > 1))
        {
            var cells = grid.Children
                .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && Grid.GetColumnSpan(c) == 1 && Grid.GetRowSpan(c) == 1)
                .GroupBy(Grid.GetRow);
            foreach (var row in cells)
            {
                var ordered = row.OrderBy(Grid.GetColumn).ToList();
                for (var i = 1; i < ordered.Count; i++)
                {
                    if (Grid.GetColumn(ordered[i]) != Grid.GetColumn(ordered[i - 1]))
                    {
                        ExpectBefore(ordered[i - 1], ordered[i], root, $"{Describe(ordered[i - 1])} clear of {Describe(ordered[i])} in {Describe(grid)}");
                    }
                }
            }
        }
    }

    private static string Describe(Control control)
    {
        var owner = control.FindAncestorOfType<UserControl>()?.GetType().Name;
        var name = string.IsNullOrEmpty(control.Name) ? control.GetType().Name : $"{control.GetType().Name}#{control.Name}";
        return owner is null ? name : $"{owner}/{name}";
    }

    // A control arranged narrower than it asked for is cut off.
    private void ExpectWhole(Control control, string what)
    {
        if (!control.IsEffectivelyVisible)
        {
            return;
        }

        var needed = control.DesiredSize.Width - control.Margin.Left - control.Margin.Right;
        Expect(control.Bounds.Width + 0.5 >= needed, $"{what} not cut off ({control.Bounds.Width:0} of {needed:0} px)");
    }

    private void ExpectBefore(Control left, Control right, Visual root, string what)
    {
        if (!left.IsEffectivelyVisible || !right.IsEffectivelyVisible || left.Bounds.Width == 0 || right.Bounds.Width == 0)
        {
            return;
        }

        var a = Bounds(left, root);
        var b = Bounds(right, root);
        Expect(a.Right <= b.X + 0.5, $"{what} ({a.Right:0} > {b.X:0})");
    }

    private void ExpectInside(Control control, Rect area, Visual root, string what)
    {
        if (!control.IsEffectivelyVisible)
        {
            return;
        }

        var r = Bounds(control, root);
        Expect(r.X >= area.X - 0.5 && r.Y >= area.Y - 0.5 && r.Right <= area.Right + 0.5 && r.Bottom <= area.Bottom + 0.5,
            $"{what} ({r} not inside {area})");
    }

    private static Rect Bounds(Control control, Visual root) =>
        control.TranslatePoint(default, root) is { } origin ? new Rect(origin, control.Bounds.Size) : default;
}
