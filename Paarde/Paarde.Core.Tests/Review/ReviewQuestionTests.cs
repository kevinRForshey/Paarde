using Paarde.Core.Review;

namespace Paarde.Core.Tests.Review;

// specs/enforced-code-review T5, T6.
public class ReviewQuestionTests
{
    private static ReviewQuestion Valid(string path = "a.cs") =>
        new(path, "What does it return?", ["one", "two", "three", "four"], 2, "Because.", 1, 2);

    [Fact]
    public void ParsesFencedJsonWithProse()
    {
        const string output = """
            Here you go:
            ```json
            {"files":[{"path":"a.cs","questions":[{"text":"Q?","options":["a","b","c","d"],"correct":1,"explanation":"E","lines":[3,5]}]},
                      {"path":"b.cs","questions":[{"text":"R?","options":["a","b","c","d"],"correct":0,"explanation":"F","lines":[2]}]}]}
            ```
            """;

        var result = ReviewQuestionParser.Parse(output);

        var a = Assert.Single(result["a.cs"]);
        Assert.Equal(("Q?", 1, "b", 3, 5), (a.Text, a.CorrectIndex, a.CorrectAnswer, a.StartLine, a.EndLine));
        Assert.Equal((2, 2), (result["b.cs"][0].StartLine, result["b.cs"][0].EndLine));
        Assert.Equal(QuestionSource.Llm, a.Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no json here")]
    [InlineData("{ not json }")]
    [InlineData("{\"other\":1}")]
    [InlineData("{\"files\":[1,{\"path\":3},{\"path\":\"a\",\"questions\":[1]}]}")]
    public void MalformedOutputGivesNoQuestions(string output) =>
        Assert.All(ReviewQuestionParser.Parse(output).Values, v => Assert.Empty(v));

    [Fact]
    public void MissingFieldsParseButFailValidation()
    {
        var parsed = ReviewQuestionParser.Parse("{\"files\":[{\"path\":\"a\",\"questions\":[{\"options\":[\"a\",2]}]}]}");

        var q = Assert.Single(parsed["a"]);
        Assert.Equal(-1, q.CorrectIndex);
        Assert.NotNull(ReviewQuestionValidator.Problem(q, 10));
    }

    [Fact]
    public void ValidatorAppliesEachRule()
    {
        var ok = Valid();
        Assert.Null(ReviewQuestionValidator.Problem(ok, 10));
        Assert.Equal("no question text", ReviewQuestionValidator.Problem(ok with { Text = " " }, 10));
        Assert.Equal("no explanation", ReviewQuestionValidator.Problem(ok with { Explanation = "" }, 10));
        Assert.Contains("options", ReviewQuestionValidator.Problem(ok with { Options = ["a", "b", "c"] }, 10));
        Assert.Contains("options", ReviewQuestionValidator.Problem(ok with { Options = ["a", "b", "c", " "] }, 10));
        Assert.Equal("options aren't distinct", ReviewQuestionValidator.Problem(ok with { Options = ["a", "b", "c", "A "] }, 10));
        Assert.Equal("correct answer out of range", ReviewQuestionValidator.Problem(ok with { CorrectIndex = 4 }, 10));
        Assert.Equal("line range outside the file", ReviewQuestionValidator.Problem(ok with { StartLine = 0 }, 10));
        Assert.Equal("line range outside the file", ReviewQuestionValidator.Problem(ok with { EndLine = 11 }, 10));
        Assert.Equal("line range outside the file", ReviewQuestionValidator.Problem(ok with { StartLine = 3, EndLine = 2 }, 10));
    }

    [Fact]
    public void ValidateSplitsKeptAndDropped()
    {
        var (valid, dropped) = ReviewQuestionValidator.Validate([Valid(), Valid() with { Text = "" }], 10);

        Assert.Single(valid);
        Assert.Equal(["a.cs: no question text"], dropped);
    }

    [Fact]
    public void PickerNeverRepeatsAndRunsOut()
    {
        var pool = new[] { Valid() with { Text = "1" }, Valid() with { Text = "2" }, Valid() with { Text = "3" } };
        var asked = new HashSet<int>();
        var random = new Random(7);

        for (var i = 0; i < 3; i++)
        {
            var picked = QuestionPicker.Pick(pool, asked, random);
            Assert.NotNull(picked);
            Assert.True(asked.Add(picked.Value.PoolIndex));
            Assert.Equal(pool[picked.Value.PoolIndex].Text, picked.Value.Question.Text);
        }

        Assert.Null(QuestionPicker.Pick(pool, asked, random));
    }

    [Fact]
    public void ShuffleKeepsTheCorrectAnswer()
    {
        var question = Valid();
        var orders = new HashSet<string>();
        var random = new Random(1);

        for (var i = 0; i < 30; i++)
        {
            var shuffled = QuestionPicker.Shuffle(question, random);
            Assert.Equal("three", shuffled.CorrectAnswer);
            Assert.Equal(question.Options.Order(), shuffled.Options.Order());
            orders.Add(string.Join(",", shuffled.Options));
        }

        Assert.True(orders.Count > 1);
    }

    [Fact]
    public void SameSeedSamePick()
    {
        var pool = Enumerable.Range(0, 5).Select(i => Valid() with { Text = $"{i}" }).ToList();

        var first = QuestionPicker.Pick(pool, new HashSet<int>(), new Random(3));
        var second = QuestionPicker.Pick(pool, new HashSet<int>(), new Random(3));

        Assert.Equal(first!.Value.PoolIndex, second!.Value.PoolIndex);
        Assert.Equal(first.Value.Question.Options, second.Value.Question.Options);
    }
}
