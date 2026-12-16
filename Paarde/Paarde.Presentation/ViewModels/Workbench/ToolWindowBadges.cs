using System.ComponentModel;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R2.5: keeps the strip badges current. Problems shows the error count
// (or warnings when there are no errors), Changes the number of changed files, Run a dot while a
// program runs. Each badge's meaning also goes in the tooltip, never colour alone.
public sealed class ToolWindowBadges
{
    public const string RunningDot = "•";

    private readonly WorkbenchLayoutViewModel _layout;
    private readonly IDiagnosticsAggregator _diagnostics;
    private readonly StatusBarViewModel _statusBar;
    private readonly RunPanelViewModel _runPanel;

    public ToolWindowBadges(
        WorkbenchLayoutViewModel layout,
        IDiagnosticsAggregator diagnostics,
        StatusBarViewModel statusBar,
        RunPanelViewModel runPanel,
        IUiDispatcher dispatcher)
    {
        _layout = layout;
        _diagnostics = diagnostics;
        _statusBar = statusBar;
        _runPanel = runPanel;

        // The aggregator raises Changed from the language server's thread.
        diagnostics.Changed += () => dispatcher.Post(RefreshProblems);
        statusBar.PropertyChanged += OnStatusBarPropertyChanged;
        runPanel.PropertyChanged += OnRunPanelPropertyChanged;

        RefreshProblems();
        RefreshChanges();
        RefreshRun();
    }

    public static (string? Text, string? Description) ProblemsBadge(int errors, int warnings) =>
        errors > 0 ? (Count(errors), Plural(errors, "error"))
        : warnings > 0 ? (Count(warnings), Plural(warnings, "warning"))
        : (null, null);

    public static (string? Text, string? Description) ChangesBadge(int changedFiles) =>
        changedFiles > 0 ? (Count(changedFiles), Plural(changedFiles, "changed file")) : (null, null);

    public static (string? Text, string? Description) RunBadge(bool isRunning) =>
        isRunning ? (RunningDot, "running") : (null, null);

    // Two digits fit the badge; more is shown as 99+.
    private static string Count(int n) => n > 99 ? "99+" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Plural(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private void OnStatusBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StatusBarViewModel.DirtyFileCount) or nameof(StatusBarViewModel.GitBranchName))
        {
            RefreshChanges();
        }
    }

    private void OnRunPanelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunPanelViewModel.IsRunning))
        {
            RefreshRun();
        }
    }

    private void RefreshProblems()
    {
        var all = _diagnostics.Diagnostics.Values.SelectMany(d => d).ToList();
        Set(ToolWindowCatalog.Problems, ProblemsBadge(
            all.Count(d => d.Severity == LspDiagnosticSeverity.Error),
            all.Count(d => d.Severity == LspDiagnosticSeverity.Warning)));
    }

    // No branch means no repository: a stale count from the last folder isn't shown.
    private void RefreshChanges() =>
        Set(ToolWindowCatalog.Git, ChangesBadge(_statusBar.GitBranchName is null ? 0 : _statusBar.DirtyFileCount));

    private void RefreshRun() => Set(ToolWindowCatalog.Run, RunBadge(_runPanel.IsRunning));

    private void Set(string id, (string? Text, string? Description) badge)
    {
        if (_layout.Find(id) is { } window)
        {
            window.BadgeText = badge.Text;
            window.BadgeDescription = badge.Description;
        }
    }
}
