using System.Diagnostics;
using System.Text;
using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T2–T4.
public class SpecLintTests
{
    private static IReadOnlyList<LintFinding> Rule(string ruleId, LintResult result) =>
        result.Findings.Where(f => f.RuleId == ruleId).ToList();

    private static LintResult Requirements(string text) => SpecLint.Check(SpecPhase.Requirements, text);

    private static LintResult Tasks(string tasks, string requirements) =>
        SpecLint.Check(SpecPhase.Tasks, tasks, RequirementIndex.Parse(requirements));

    // A rule that flags every line containing "X", to test the engine on its own.
    private sealed class FlagX : ILintRule
    {
        public string Id => "X1";

        public IEnumerable<LintFinding> Run(LintContext context)
        {
            for (var i = 0; i < context.Lines.Count; i++)
            {
                if (context.Lines[i].Contains('X'))
                {
                    yield return new LintFinding(Id, LintSeverity.Error, i + 1, "x");
                }
            }

            yield return new LintFinding(Id, LintSeverity.Warning, 0, "document");
        }
    }

    private static LintResult RunFlagX(string text) =>
        SpecLint.Check(new LintContext(SpecPhase.Design, text), [new FlagX()]);

    // ---- T2: engine ----

    [Fact]
    public void IgnoreOnTheSameLineOrTheLineAboveSuppressesAndCounts()
    {
        var result = RunFlagX("""
            X one <!-- paarde-ignore: X1 -->
            <!-- paarde-ignore: Q9, x1 -->
            X two
            X three
            """);

        Assert.Equal([0, 4], result.Findings.Select(f => f.Line));
        Assert.Equal(2, result.IgnoredCount);
    }

    [Fact]
    public void IgnoreForAnotherRuleOrTwoLinesUpDoesNothing()
    {
        var result = RunFlagX("""
            <!-- paarde-ignore: R1.3.3 -->

            X here
            """);

        Assert.Contains(result.Findings, f => f.Line == 3);
        Assert.Equal(0, result.IgnoredCount);
    }

    [Fact]
    public void FindingsAreSortedAndCounted()
    {
        var result = RunFlagX("X\nnothing\nX\n");

        Assert.Equal([0, 1, 3], result.Findings.Select(f => f.Line));
        Assert.Equal(2, result.ErrorCount);
        Assert.Equal(1, result.WarningCount);
        Assert.True(result.HasErrors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n\n ")]
    public void EmptyDocumentHasNoFindings(string text) => Assert.Same(LintResult.Empty, RunFlagX(text));

    // ---- T3: requirements rules ----

    // AC-1
    [Fact]
    public void DuplicateIdIsAnErrorOnTheSecondDefinitionAndVagueTermAWarning()
    {
        var result = Requirements("""
            ### R2 — Gates

            - **R2.1** Status.

            ### R2 — Again

            ### R3 — Speed

            - **R3.1** Loading should be fast.

            - **AC-1** It works.
            """);

        var duplicate = Assert.Single(Rule("R1.3.1", result));
        Assert.Equal((LintSeverity.Error, 5), (duplicate.Severity, duplicate.Line));
        Assert.Contains("line 1", duplicate.Message);

        var vague = Assert.Single(Rule("R1.3.3", result));
        Assert.Equal((LintSeverity.Warning, 9), (vague.Severity, vague.Line));
        Assert.Contains("\"fast\" in R3.1", vague.Message);
        Assert.Equal(1, result.ErrorCount);
    }

    [Fact]
    public void IdWithoutTextIsAnErrorUnlessItHasChildrenOrWrappedText()
    {
        var result = Requirements("""
            ### R1

            - **R1.1** Has text.

            - **R2**

            - **R3**
              The text wraps onto this line.

            - **AC-1** Works.
            """);

        var finding = Assert.Single(Rule("R1.3.2", result));
        Assert.Equal(5, finding.Line);
        Assert.Contains("R2", finding.Message);
    }

    [Theory]
    [InlineData("- **R1** It must be user-friendly.", "user-friendly")]
    [InlineData("- **R1** Retry as needed.", "as needed")]
    [InlineData("- **R1** Files, folders, etc.", "etc.")]
    [InlineData("- **NFR-1** Fast.", "fast")]
    [InlineData("- **R1** Show some rows.", "some")]
    [InlineData("- **R1** Export CSV and/or JSON.", "and/or")]
    [InlineData("- **R1** Cache the rows If Possible.", "if possible")]
    [InlineData("- **R1** Scale as appropriate.", "as appropriate")] // the phrase, not "appropriate" on its own
    [InlineData("- **R1** Respond QUICKLY.", "quickly")]
    public void VagueTermsAreFoundWholeWordAndCaseInsensitive(string line, string term)
    {
        var finding = Assert.Single(Rule("R1.3.3", Requirements(line + "\n\n- **AC-1** Works.")));
        Assert.Contains($"\"{term}\"", finding.Message);
    }

    [Theory]
    [InlineData("- **R1** Something breakfast steadfast handsome.")] // only inside other words
    [InlineData("- **R1** A fast-paced, some-what, etcetera list.")]   // part of a hyphenated or longer word
    [InlineData("- **R1** Save as needs be, and/order, if possibly.")]  // phrases that only start like a term
    [InlineData("- **R1** Reject the word \"fast\" in names.")]       // quoted mention
    [InlineData("- **R1** Call `Fast()` first.")]                     // code
    [InlineData("### R1 — Make it fast\n\n- **R1.1** Under 50 ms.")]   // parent with children
    public void VagueTermRuleIgnoresMentionsAndParents(string text) =>
        Assert.Empty(Rule("R1.3.3", Requirements(text + "\n\n- **AC-1** Works.")));

    [Fact]
    public void VagueTermsInContextProseAreNotFlagged() =>
        Assert.Empty(Rule("R1.3.3", Requirements("""
            ## Context

            Today it is slow and some people find it hard; it should be fast and easy.

            - **R1** Opens in under 1 s.
            - **AC-1** Measured.
            """)));

    [Fact]
    public void VagueTermOnAWrappedLineReportsThatLine()
    {
        var finding = Assert.Single(Rule("R1.3.3", Requirements("""
            - **R1** The import keeps the layout and
              handles tables appropriately.
            - **AC-1** Works.
            """)));

        Assert.Equal(2, finding.Line);
    }

    [Fact]
    public void MissingAcceptanceCriteriaIsADocumentWarning()
    {
        var finding = Assert.Single(Rule("R1.3.4", Requirements("- **R1** Do it.")));
        Assert.Equal((LintSeverity.Warning, 0), (finding.Severity, finding.Line));

        Assert.Empty(Rule("R1.3.4", Requirements("- **R1** Do it.\n- **AC-1** Done.")));
        Assert.Empty(Rule("R1.3.4", Requirements("Just prose, no IDs.")));
    }

    [Fact]
    public void PlaceholdersAndTemplateSampleTextAreFlagged()
    {
        var result = Requirements(SpecTemplates.Requirements("Demo") + """

            - **R2** Format TBD.
            - **R3** Which one??? Decide.
            - **R4** Keep the todo list and `TODO` markers in code.

            ```
            TODO inside a fence
            ```
            """);

        // The sample title and text, TBD, and ??? — not "todo list", `TODO` in code, or the fence.
        var findings = Rule("R1.3.5", result);
        Assert.Equal(4, findings.Count);
        Assert.Contains("sample", findings[0].Message);
        Assert.Contains("sample", findings[1].Message);
        Assert.Contains("\"TBD\"", findings[2].Message);
        Assert.Contains("\"???\"", findings[3].Message);
    }

    [Fact]
    public void TemplateGuidanceCommentsAreNotPlaceholders() =>
        Assert.Empty(Rule("R1.3.5", SpecLint.Check(SpecPhase.Design, SpecTemplates.Design("Demo"))));

    // AC-2
    [Fact]
    public void IgnoreCommentRemovesTheVagueWarning()
    {
        var result = Requirements("""
            <!-- paarde-ignore: R1.3.3 -->
            - **R3.1** Loading should be fast.
            - **AC-1** It works.
            """);

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.IgnoredCount);
    }

    // ---- T4: tasks and design rules ----

    private const string Reqs = """
        ### R1 — One

        - **R1.1** First.
        - **R1.2** Second.

        - **AC-1** Works.
        """;

    // AC-3
    [Fact]
    public void UnknownReferenceIsAnErrorAndUncoveredAWarning()
    {
        var result = Tasks("""
            - [ ] T1 Build it _(R1.1)_
            - [ ] T2 Other _(R9)_
            """, Reqs);

        var unknown = Assert.Single(Rule("R1.4.1", result));
        Assert.Equal((LintSeverity.Error, 2), (unknown.Severity, unknown.Line));
        Assert.Contains("T2 refers to R9", unknown.Message);

        var uncovered = Assert.Single(Rule("R1.4.4", result));
        Assert.Equal((LintSeverity.Warning, 0), (uncovered.Severity, uncovered.Line));
        Assert.Contains("R1.2", uncovered.Message);
    }

    [Fact]
    public void DuplicateTaskIdIsAnError()
    {
        var finding = Assert.Single(Rule("R1.4.2", Tasks("""
            - [ ] T1 One _(R1.1)_
            - [x] T2 Two _(R1.2)_
            - [ ] T1 Again _(R1.2)_
            """, Reqs)));

        Assert.Equal(3, finding.Line);
        Assert.Contains("line 1", finding.Message);
    }

    [Fact]
    public void TaskWithoutReferenceIsAWarning()
    {
        var finding = Assert.Single(Rule("R1.4.3", Tasks("""
            - [ ] T1 One _(R1)_
            - [ ] Write the docs
            """, Reqs)));

        Assert.Equal(2, finding.Line);
        Assert.Contains("\"Write the docs\"", finding.Message);
    }

    [Fact]
    public void ParentTasksAreNotCheckedForReferences() =>
        Assert.Empty(Rule("R1.4.3", Tasks("""
            - [ ] Phase
              - [ ] T1 One _(R1)_
            """, Reqs)));

    [Fact]
    public void ReferenceRulesStayQuietWithoutRequirementIds()
    {
        const string tasks = "- [ ] T1 Do a thing\n- [ ] T2 Another _(R4)_\n";

        Assert.Empty(SpecLint.Check(SpecPhase.Tasks, tasks).Findings);
        Assert.Empty(Tasks(tasks, "Prose only.").Findings);
    }

    [Fact]
    public void DesignOnlyChecksPlaceholders()
    {
        var result = SpecLint.Check(SpecPhase.Design, """
            ## Approach

            Fast and easy. Storage format TBD.

            - **R1** duplicate
            - **R1** duplicate
            """);

        Assert.Equal("R1.3.5", Assert.Single(result.Findings).RuleId);
    }

    [Fact]
    public void LargeRequirementsDocumentIsCheckedQuickly()
    {
        var text = new StringBuilder();
        for (var r = 1; text.Length == 0 || CountLines(text) < 2000; r++)
        {
            text.Append("### R").Append(r).AppendLine(" — Area");
            text.AppendLine();
            for (var c = 1; c <= 8; c++)
            {
                text.Append("- **R").Append(r).Append('.').Append(c).AppendLine("** The system records the value and")
                    .AppendLine("  shows it in the list, some of the time.");
            }

            text.AppendLine();
        }

        var source = text.ToString();
        SpecLint.Check(SpecPhase.Requirements, source); // warm up regexes and JIT

        // NFR-2. Best of three, so a busy CI runner (and coverage instrumentation) doesn't make it flaky.
        var best = long.MaxValue;
        LintResult? result = null;
        for (var run = 0; run < 3; run++)
        {
            var watch = Stopwatch.StartNew();
            result = SpecLint.Check(SpecPhase.Requirements, source);
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        Assert.NotEmpty(result!.Findings);
        Assert.True(best < 50, $"Took {best} ms");
    }

    private static int CountLines(StringBuilder text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                count++;
            }
        }

        return count;
    }
}
