using Paarde.Core.Review;
using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Review;

// specs/enforced-code-review T7b.
public class LocalQuestionGeneratorTests
{
    private const string Original = """
        public int Count(string text)
        {
            var total = text.Length;
            return total * 2;
        }
        public string Name => "counter-service";
        // trailing comment line here
        """;

    private const string Selected = """
        public int Count(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            var total = text.Trim().Length;
            return total * 2;
        }
        public string Name => "counter-service";
        """;

    private static void AssertWellFormed(IEnumerable<ReviewQuestion> questions, int lineCount)
    {
        foreach (var q in questions)
        {
            Assert.Equal(QuestionSource.Local, q.Source);
            Assert.Equal(4, q.Options.Count);
            Assert.Equal(4, q.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.InRange(q.CorrectIndex, 0, 3);
            Assert.False(string.IsNullOrWhiteSpace(q.Explanation));
            Assert.InRange(q.StartLine, 0, lineCount);
        }
    }

    [Fact]
    public void AsksWhichLineAChangeAddsAndRemoves()
    {
        var file = new ReviewInput("Counter.cs", Original, Selected);

        var questions = LocalQuestionGenerator.Generate(file, [file], null, new Random(1));

        Assert.Contains(questions, q => q.Text.Contains("add") && q.CorrectAnswer.Contains("ThrowIfNull") || q.CorrectAnswer.Contains("Trim()"));
        Assert.Contains(questions, q => q.Text.Contains("remove") && !q.HasLines);
        var added = questions.First(q => q.Text.Contains("add"));
        Assert.Equal(added.CorrectAnswer, Selected.Split('\n')[added.StartLine - 1].Trim());
        AssertWellFormed(questions, Selected.Split('\n').Length);
    }

    [Fact]
    public void NothingToAskWhenTooFewDistractors()
    {
        var file = new ReviewInput("a.cs", "x\n", "x\nint meaningfulLine = 1;\n");

        Assert.Empty(LocalQuestionGenerator.Generate(file, [file], null, new Random(1)));
    }

    [Fact]
    public void ShortAndSymbolOnlyLinesAreNotCandidates()
    {
        Assert.Empty(LocalQuestionGenerator.Candidates(["}", "short", "   ", "----------------", "// ===========  "]));
        Assert.Single(LocalQuestionGenerator.Candidates(["var total = 12;", "  var total = 12;  "]));
    }

    [Fact]
    public void NewFileUsesOtherFilesForDistractors()
    {
        var file = new ReviewInput("New.cs", "", "public sealed class NewThing\n{\n    public int Value { get; }\n}\n");
        var other = new ReviewInput("Other.cs", "", "public sealed class OtherThing\npublic string Label { get; }\nprivate readonly int _counter;\nvar something = Compute();\n");

        var questions = LocalQuestionGenerator.Generate(file, [file, other], null, new Random(2));

        Assert.NotEmpty(questions);
        Assert.All(questions, q => Assert.Contains(q.CorrectAnswer, file.SelectedContent));
        Assert.All(questions, q => Assert.Equal(3, q.Options.Count(o => other.SelectedContent.Contains(o))));
        AssertWellFormed(questions, 5);
    }

    [Fact]
    public void RequirementsAskAboutIdsAndTexts()
    {
        const string requirements = """
            # Requirements
            - **R1.1** The settings page offers three review modes.
            - **R1.2** Large changes are measured from selected hunks.
            - **R2.1** Every changed file gets its own row on the page.
            - **R2.2** The checkbox lives only in the selected file's panel.
            - **R3.1** Questions are multiple choice with four options.
            """;
        var file = new ReviewInput("specs/x/requirements.md", "", requirements);

        var questions = LocalQuestionGenerator.Generate(file, [file], SpecPhase.Requirements, new Random(4));

        Assert.Contains(questions, q => q.Text.StartsWith("Which requirement says", StringComparison.Ordinal) && q.Options.All(o => o.StartsWith('R')));
        Assert.Contains(questions, q => q.Text.StartsWith("What does R", StringComparison.Ordinal));
        AssertWellFormed(questions, 7);
    }

    [Fact]
    public void TasksAskWhichRequirementATaskCovers()
    {
        const string tasks = """
            # Tasks
            - [ ] T1 Settings section _(R1.1)_
            - [ ] T2 Measure size _(R1.2)_
            - [x] T3 Page rows _(R2.1)_
            - [ ] T4 Checkbox panel _(R2.2)_
            - [ ] T5 Question model _(R3.1)_
            """;
        var file = new ReviewInput("specs/x/tasks.md", "", tasks);

        var questions = LocalQuestionGenerator.Generate(file, [file], SpecPhase.Tasks, new Random(5));

        var q = Assert.Single(questions.Where(q => q.Text.StartsWith("Which requirement does this task cover", StringComparison.Ordinal)).Take(1));
        Assert.DoesNotContain("_(", q.Text);
        AssertWellFormed(questions, 7);
    }

    // T22: this repo's tasks files wrap "_(R1.1)_" onto the next line, and a dated note can name
    // requirements the task doesn't cover.
    [Fact]
    public void TasksReadReferencesFromWrappedLines_ButNotFromNotes()
    {
        const string tasks = """
            # Tasks
            - [x] T1 Settings section with the three modes and
                  the thresholds. _(R1.1)_
                  _2026-12-10: Built. R9.9 is someone else's._
            - [ ] T2 Measure the change set's size
                  _(R1.2)_
            - [ ] T3 Page rows for each file _(R2.1)_
            - [ ] T4 Checkbox panel beside the diff
                  _(R2.2)_
            """;
        var file = new ReviewInput("specs/x/tasks.md", "", tasks);

        var questions = LocalQuestionGenerator.Generate(file, [file], SpecPhase.Tasks, new Random(5))
            .Where(q => q.Text.StartsWith("Which requirement does this task cover", StringComparison.Ordinal)).ToList();

        Assert.Equal(3, questions.Count);
        Assert.All(questions, q => Assert.Matches(@"^R[12]\.\d$", q.CorrectAnswer));
        Assert.DoesNotContain(questions.SelectMany(q => q.Options), o => o == "R9.9");
        AssertWellFormed(questions, 10);
    }

    // R3.11: a tasks file with no references asks which option is one of its tasks.
    [Fact]
    public void TasksWithoutReferencesAskWhichIsATaskInTheList()
    {
        const string tasks = """
            # Tasks
            - [ ] T1 Add the settings section for review
            - [ ] T2 Measure how large the change set is
            - [x] T3 Show a row for each changed file
            """;
        const string otherTasks = """
            # Other tasks
            - [ ] T1 Parse the CSV export into rows
            - [ ] T2 Write the importer's error report
            - [ ] T3 Retry a failed upload twice
            """;
        var file = new ReviewInput("specs/x/tasks.md", "", tasks);
        var other = new ReviewInput("specs/y/tasks.md", "", otherTasks);

        var questions = LocalQuestionGenerator.Generate(file, [file, other], SpecPhase.Tasks, new Random(5));

        Assert.Equal(3, questions.Count);
        var own = new[] { "Add the settings section for review", "Measure how large the change set is", "Show a row for each changed file" };
        Assert.All(questions, q =>
        {
            Assert.Equal("Which of these is a task in this list?", q.Text);
            Assert.Contains(q.CorrectAnswer, own);
            Assert.Single(q.Options, o => own.Contains(o));
        });
        AssertWellFormed(questions, 5);
    }

    [Fact]
    public void DesignAsksWhichSectionContainsASentence()
    {
        const string design = """
            # Design
            ## Overview
            The review sits inside the Build step as a sub-state.
            ## Data model
            Each row keeps a hash of the content it was reviewed against.
            ```
            code fences are ignored entirely here
            ```
            ## Questions
            Questions come from a separate LLM run with no session.
            ## Risks
            People may click through options until one is right.
            """;
        var file = new ReviewInput("specs/x/design.md", "", design);

        var questions = LocalQuestionGenerator.Generate(file, [file], SpecPhase.Design, new Random(6));

        Assert.NotEmpty(questions);
        Assert.All(questions, q => Assert.StartsWith("Which section contains", q.Text));
        Assert.DoesNotContain(questions, q => q.Text.Contains("code fences"));
        AssertWellFormed(questions, 13);
    }

    [Fact]
    public void DesignWithTooFewHeadingsHasNothingToAsk()
    {
        var file = new ReviewInput("specs/x/design.md", "", "# A\nSome sentence that is long enough.\n## B\nAnother sentence long enough here.\n");

        Assert.Empty(LocalQuestionGenerator.Generate(file, [file], SpecPhase.Design, new Random(1)));
    }

    [Fact]
    public void SameSeedSameQuestions()
    {
        var file = new ReviewInput("Counter.cs", Original, Selected);

        var a = LocalQuestionGenerator.Generate(file, [file], null, new Random(9));
        var b = LocalQuestionGenerator.Generate(file, [file], null, new Random(9));

        Assert.Equal(a.Select(q => string.Join("|", q.Options)), b.Select(q => string.Join("|", q.Options)));
    }
}
