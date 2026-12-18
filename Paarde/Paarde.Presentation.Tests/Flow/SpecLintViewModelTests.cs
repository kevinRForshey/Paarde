using Paarde.Core.Specs;
using Paarde.Presentation.Tests.Fakes;
using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Tests.Flow;

// specs/spec-closed-loop T5: the Check panel's view model and its place in a phase.
public class SpecLintViewModelTests : IDisposable
{
    private const string CleanRequirements = "### R1 — List\n\n- **R1.1** Show the rows.\n\n- **AC-1** Rows show.\n";
    private const string DuplicateRequirements = "### R1 — List\n\n- **R1.1** Show.\n- **R1.1** Again.\n\n- **AC-1** Rows show.\n";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("PaardeLint_").FullName, "todo");
    private readonly FakeDialogService _dialog = new();
    private readonly FakeUiDispatcher _dispatcher = new();

    public SpecLintViewModelTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    private SpecFolder Spec => SpecFolder.ForFolder(_folder);

    private void Write(SpecPhase phase, string text) => File.WriteAllText(Spec.PathFor(phase)!, text);

    private SpecWorkspaceViewModel Open() => new(Spec, _dialog, _dispatcher, new FakeSpecFolderWatcher(), () => Now);

    [Theory]
    [InlineData(0, 0, 0, "No problems found")]
    [InlineData(1, 0, 0, "1 error")]
    [InlineData(2, 3, 0, "2 errors · 3 warnings")]
    [InlineData(0, 1, 2, "1 warning · 2 ignored")]
    [InlineData(0, 0, 1, "No problems found · 1 ignored")]
    public void SummaryCountsErrorsWarningsAndIgnored(int errors, int warnings, int ignored, string expected)
    {
        var findings = Enumerable.Repeat(new LintFinding("E", LintSeverity.Error, 1, "e"), errors)
            .Concat(Enumerable.Repeat(new LintFinding("W", LintSeverity.Warning, 2, "w"), warnings))
            .ToList();

        Assert.Equal(expected, SpecLintViewModel.SummaryOf(new LintResult(findings, ignored)));
    }

    [Fact]
    public void SavedDocumentIsCheckedOnOpen()
    {
        Write(SpecPhase.Requirements, DuplicateRequirements);
        using var ws = Open();
        var lint = ws[SpecPhase.Requirements].Lint;

        Assert.True(ws[SpecPhase.Requirements].ShowCheckPanel);
        Assert.Equal("1 error", lint.Summary);
        Assert.True(lint.HasErrors);
        var row = Assert.Single(lint.Findings);
        Assert.Equal((4, "Line 4", "Error"), (row.Line, row.LineText, row.SeverityText));
        Assert.StartsWith("Error, Line 4: R1.1 is already defined", row.AccessibleName);
    }

    [Fact]
    public void MissingPhaseShowsNoPanel()
    {
        using var ws = Open();

        Assert.False(ws[SpecPhase.Design].ShowCheckPanel);
    }

    [Fact]
    public void TypingIsCheckedAfterThePause()
    {
        Write(SpecPhase.Requirements, CleanRequirements);
        using var ws = Open();
        var phase = ws[SpecPhase.Requirements];
        phase.EditCommand.Execute(null);

        phase.EditText = DuplicateRequirements;

        Assert.Equal("No problems found", phase.Lint.Summary);
        var timer = Assert.Single(_dispatcher.CreatedTimers);
        Assert.True(timer.IsRunning);
        Assert.Equal(SpecLintViewModel.Debounce, timer.Interval);

        timer.Tick();

        Assert.False(timer.IsRunning);
        Assert.Equal("1 error", phase.Lint.Summary);
        Assert.True(phase.ShowCheckPanel);
    }

    [Fact]
    public void CancellingAnEditChecksTheSavedDocumentAgain()
    {
        Write(SpecPhase.Requirements, CleanRequirements);
        using var ws = Open();
        var phase = ws[SpecPhase.Requirements];
        phase.EditCommand.Execute(null);
        phase.EditText = DuplicateRequirements;
        _dispatcher.CreatedTimers[0].Tick();

        phase.CancelEditCommand.Execute(null);

        Assert.False(phase.Lint.HasErrors);
        Assert.False(_dispatcher.CreatedTimers[0].IsRunning);
    }

    [Fact]
    public void TasksAreCheckedAgainstTheRequirements()
    {
        Write(SpecPhase.Requirements, CleanRequirements);
        Write(SpecPhase.Tasks, "- [ ] T1 Show _(R1.1)_\n- [ ] T2 Other _(R7)_\n");
        using var ws = Open();

        var finding = Assert.Single(ws[SpecPhase.Tasks].Lint.Findings);
        Assert.Equal("R1.4.1", finding.RuleId);
    }

    [Fact]
    public void GoingToAFindingOpensTheEditorAndRequestsTheLine()
    {
        Write(SpecPhase.Requirements, DuplicateRequirements);
        using var ws = Open();
        var phase = ws[SpecPhase.Requirements];
        var requested = new List<int>();
        phase.GoToLineRequested += (_, line) => requested.Add(line);

        phase.Lint.GoToCommand.Execute(phase.Lint.Findings[0]);

        Assert.True(phase.IsEditing);
        Assert.Equal([4], requested);
    }

    [Fact]
    public void WholeDocumentFindingsHaveNowhereToGo()
    {
        Write(SpecPhase.Requirements, "- **R1** Show.\n");
        using var ws = Open();
        var phase = ws[SpecPhase.Requirements];
        var row = Assert.Single(phase.Lint.Findings);

        Assert.Equal("Whole document", row.LineText);
        Assert.False(phase.Lint.GoToCommand.CanExecute(row));
    }

    // R1.6
    [Fact]
    public async Task ApprovingADocumentWithErrorsAsksFirst()
    {
        Write(SpecPhase.Requirements, DuplicateRequirements);
        using var ws = Open();
        _dialog.ConfirmResultToReturn = false;

        await ws[SpecPhase.Requirements].ApproveCommand.ExecuteAsync(null);

        Assert.Equal("Approve requirements with errors?", _dialog.LastConfirmTitle);
        Assert.Null(SpecStatusFile.Read(_folder).GetApproval(SpecPhase.Requirements));

        _dialog.ConfirmResultToReturn = true;
        await ws[SpecPhase.Requirements].ApproveCommand.ExecuteAsync(null);

        Assert.NotNull(SpecStatusFile.Read(_folder).GetApproval(SpecPhase.Requirements));
    }

    [Fact]
    public async Task WarningsDoNotAsk()
    {
        Write(SpecPhase.Requirements, "### R1 — List\n\n- **R1.1** Show it quickly.\n");
        using var ws = Open();

        await ws[SpecPhase.Requirements].ApproveCommand.ExecuteAsync(null);

        Assert.Equal(0, _dialog.ConfirmCallCount);
        Assert.NotNull(SpecStatusFile.Read(_folder).GetApproval(SpecPhase.Requirements));
    }
}
