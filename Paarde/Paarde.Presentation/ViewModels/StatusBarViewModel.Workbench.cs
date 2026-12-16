using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.ViewModels;

// One "project › Spec › Tasks" segment; Command is null for the last one (where you are).
public sealed record BreadcrumbSegment(string Text, ICommand? Command)
{
    public bool IsLink => Command is not null;
}

// specs/passenger-style-shell R7.2–R7.5: what the status bar shows in the new shell, on every page:
// a breadcrumb of where you are, a short-lived message, error and warning counts, and a slot for
// usability-improvement T19's token savings (hidden until then).
public partial class StatusBarViewModel
{
    public static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    private IFlowCoordinator? _coordinator;
    private IDiagnosticsAggregator? _diagnostics;
    private IUiTimer? _messageTimer;

    public ObservableCollection<BreadcrumbSegment> Breadcrumb { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? message;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems), nameof(ProblemsText))]
    private int errorCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblems), nameof(ProblemsText))]
    private int warningCount;

    public bool HasProblems => ErrorCount + WarningCount > 0;

    // "2 errors, 1 warning": the counts in words, for the tooltip and screen readers (R8.5).
    public string ProblemsText => $"{Plural(ErrorCount, "error")}, {Plural(WarningCount, "warning")}";

    // R7.5: filled by usability-improvement T19; null hides the slot.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTokenSavings))]
    private string? tokenSavingsText;

    public bool HasTokenSavings => !string.IsNullOrEmpty(TokenSavingsText);

    // Shows text for a few seconds ("Saved tasks.md"); a newer message replaces it.
    public void ShowMessage(string text)
    {
        Message = text;
        _messageTimer ??= _uiDispatcher.CreateTimer(MessageDuration, () =>
        {
            _messageTimer?.Stop();
            Message = null;
        });
        _messageTimer.Stop();
        _messageTimer.Start();
    }

    private void AttachWorkbench(IFlowCoordinator? coordinator, IDiagnosticsAggregator? diagnostics)
    {
        _coordinator = coordinator;
        _diagnostics = diagnostics;
        if (coordinator is not null)
        {
            coordinator.StateChanged += (_, _) => RefreshBreadcrumb();
            coordinator.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IFlowCoordinator.ActivePage))
                {
                    AttachBreadcrumbPage(coordinator.ActivePage);
                }

                RefreshBreadcrumb();
            };
            AttachBreadcrumbPage(coordinator.ActivePage);
        }

        if (diagnostics is not null)
        {
            diagnostics.Changed += () => _uiDispatcher.Post(RefreshProblemCounts);
            RefreshProblemCounts();
        }
    }

    private Contracts.ViewModels.IFlowStepPage? _breadcrumbPage;

    private void AttachBreadcrumbPage(Contracts.ViewModels.IFlowStepPage? page)
    {
        if (ReferenceEquals(page, _breadcrumbPage))
        {
            return;
        }

        if (_breadcrumbPage is not null)
        {
            _breadcrumbPage.PropertyChanged -= OnBreadcrumbPageChanged;
        }

        _breadcrumbPage = page;
        if (page is not null)
        {
            page.PropertyChanged += OnBreadcrumbPageChanged;
        }
    }

    private void OnBreadcrumbPageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Contracts.ViewModels.IFlowStepPage.FlowLocation))
        {
            RefreshBreadcrumb();
        }
    }

    public void RefreshBreadcrumb()
    {
        if (_coordinator is not { } coordinator)
        {
            return;
        }

        var segments = new List<BreadcrumbSegment>();
        var path = coordinator.WorkingDirectoryPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            segments.Add(new BreadcrumbSegment(Workbench.MainToolbarViewModel.FolderName(path), new RelayCommand(() => coordinator.GoTo(FlowStep.Folder))));
        }

        var page = coordinator.ActivePage;
        var step = page?.FlowStep ?? coordinator.CurrentStep;
        if (step != FlowStep.Done)
        {
            segments.Add(new BreadcrumbSegment(FlowNames.Step(step), new RelayCommand(() => coordinator.GoTo(step))));
        }

        if (page?.FlowLocation is { Length: > 0 } location)
        {
            segments.Add(new BreadcrumbSegment(location, null));
        }

        // The last segment is where you are, so it isn't a link.
        if (segments.Count > 0 && segments[^1].Command is not null)
        {
            segments[^1] = segments[^1] with { Command = null };
        }

        if (segments.SequenceEqual(Breadcrumb, BreadcrumbTextComparer.Instance))
        {
            return;
        }

        Breadcrumb.Clear();
        foreach (var segment in segments)
        {
            Breadcrumb.Add(segment);
        }
    }

    private void RefreshProblemCounts()
    {
        if (_diagnostics is null)
        {
            return;
        }

        var all = _diagnostics.Diagnostics.Values.SelectMany(d => d).ToList();
        ErrorCount = all.Count(d => d.Severity == LspDiagnosticSeverity.Error);
        WarningCount = all.Count(d => d.Severity == LspDiagnosticSeverity.Warning);
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private sealed class BreadcrumbTextComparer : IEqualityComparer<BreadcrumbSegment>
    {
        public static readonly BreadcrumbTextComparer Instance = new();

        public bool Equals(BreadcrumbSegment? x, BreadcrumbSegment? y) => x?.Text == y?.Text && x?.IsLink == y?.IsLink;

        public int GetHashCode(BreadcrumbSegment obj) => obj.Text.GetHashCode(StringComparison.Ordinal);
    }
}
