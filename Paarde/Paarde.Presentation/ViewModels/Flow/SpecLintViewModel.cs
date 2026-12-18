using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Specs;
using Paarde.Presentation.Contracts.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/spec-closed-loop R1.1, R1.2, R1.8: the Check panel under a phase document. A saved
// document is checked at once; typing in the editor is checked 500 ms after the last key, on the UI
// thread (the check takes well under NFR-2's 50 ms).
public sealed partial class SpecLintViewModel : ObservableObject
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private readonly SpecPhase _phase;
    private readonly Action<int> _goToLine;
    private IUiTimer? _timer;
    private string _pendingText = string.Empty;
    private RequirementIndex? _pendingRequirements;

    internal SpecLintViewModel(SpecPhase phase, IUiDispatcher dispatcher, Action<int> goToLine)
    {
        _phase = phase;
        _goToLine = goToLine;
        Dispatcher = dispatcher;
    }

    private IUiDispatcher Dispatcher { get; }

    public ObservableCollection<SpecLintFindingRow> Findings { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ErrorCount), nameof(WarningCount), nameof(HasErrors), nameof(ErrorBadgeText), nameof(HasFindings), nameof(Summary),
        nameof(AccessibleName))]
    private LintResult result = LintResult.Empty;

    // False until something has been checked, so an empty, missing phase shows no panel.
    [ObservableProperty]
    private bool hasChecked;

    public int ErrorCount => Result.ErrorCount;

    public int WarningCount => Result.WarningCount;

    public bool HasErrors => Result.HasErrors;

    // R1.8: the marker on the phase's status chip.
    public string ErrorBadgeText => Count(ErrorCount, "error");

    public bool HasFindings => Result.Findings.Count > 0;

    // R1.8: "No problems found", "2 errors · 3 warnings", with "· 1 ignored" when R1.7 hid some.
    public string Summary => SummaryOf(Result);

    public string AccessibleName => "Spec check: " + Summary;

    public static string SummaryOf(LintResult result)
    {
        var parts = new List<string>();
        if (result.ErrorCount > 0)
        {
            parts.Add(Count(result.ErrorCount, "error"));
        }

        if (result.WarningCount > 0)
        {
            parts.Add(Count(result.WarningCount, "warning"));
        }

        if (parts.Count == 0)
        {
            parts.Add("No problems found");
        }

        if (result.IgnoredCount > 0)
        {
            parts.Add($"{result.IgnoredCount} ignored");
        }

        return string.Join(" · ", parts);
    }

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";

    // A saved document: check now, and drop any check still waiting on typing.
    public void CheckNow(string text, RequirementIndex? requirements)
    {
        _timer?.Stop();
        Apply(SpecLint.Check(_phase, text, requirements));
    }

    // Typing: check once the user pauses (R1.1).
    public void Schedule(string text, RequirementIndex? requirements)
    {
        _pendingText = text;
        _pendingRequirements = requirements;
        _timer ??= Dispatcher.CreateTimer(Debounce, () =>
        {
            _timer!.Stop();
            Apply(SpecLint.Check(_phase, _pendingText, _pendingRequirements));
        });
        _timer.Stop();
        _timer.Start();
    }

    private void Apply(LintResult lint)
    {
        Findings.Clear();
        foreach (var finding in lint.Findings)
        {
            Findings.Add(new SpecLintFindingRow(finding, GoToCommand));
        }

        Result = lint;
        HasChecked = true;
    }

    // R1.2: moves the editor caret to the finding's line. Whole-document findings have no line.
    [RelayCommand(CanExecute = nameof(CanGoTo))]
    private void GoTo(SpecLintFindingRow? row)
    {
        if (row is { CanGoTo: true })
        {
            _goToLine(row.Line);
        }
    }

    private static bool CanGoTo(SpecLintFindingRow? row) => row is { CanGoTo: true };
}

public sealed class SpecLintFindingRow(LintFinding finding, System.Windows.Input.ICommand? goTo = null)
{
    // The panel's GoToCommand, here so a row's button needn't reach up the visual tree for it.
    public System.Windows.Input.ICommand? GoToCommand { get; } = goTo;

    public LintFinding Finding { get; } = finding;

    public string RuleId => Finding.RuleId;

    public string Message => Finding.Message;

    public int Line => Finding.Line;

    public bool IsError => Finding.Severity == LintSeverity.Error;

    public bool CanGoTo => Finding.Line > 0;

    public string Glyph => IsError ? "✕" : "⚠";

    // NFR-6: severity is said in words as well as shown by the icon's colour.
    public string SeverityText => IsError ? "Error" : "Warning";

    public string LineText => CanGoTo ? $"Line {Finding.Line}" : "Whole document";

    public string AccessibleName => $"{SeverityText}, {LineText}: {Message} ({RuleId})";
}
