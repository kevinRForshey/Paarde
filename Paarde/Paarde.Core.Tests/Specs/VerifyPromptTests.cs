using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T23 (R4.4, R4.5).
public sealed class VerifyPromptTests
{
    private const string Requirements = """
        - **R1** Sign in.
          - **R1.1** With a password.
          - **R1.2** With a passkey.
        - **R2** Sign out.
        """;

    private const string Tasks = """
        - [x] T1 Password form _(R1.1)_
        - [ ] T2 Sign-out button _(R2)_
        """;

    private static readonly DateTimeOffset At = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static (SpecTrace Trace, IReadOnlyList<VerificationItem> Items) Setup(IReadOnlyList<TraceEntry> entries, IReadOnlyList<IdMention> mentions)
    {
        var index = RequirementIndex.Parse(Requirements);
        var tasks = SpecParser.Parse(Tasks);
        var trace = SpecTrace.Build(index, TraceabilityReport.Build(index, tasks), TaskIdAssigner.Assign(tasks), entries, mentions);
        return (trace, VerificationPlan.Build(index, trace, mentions, null, new Dictionary<string, AgentVerdict>(), new Dictionary<string, UserVerdict>()));
    }

    [Fact]
    public void TheInstructionsAreEmbedded()
    {
        Assert.Contains("\"verdict\"", VerifyPrompt.InstructionText);
        Assert.Contains("unsure", VerifyPrompt.InstructionText);
    }

    [Fact]
    public void FilesForPutsChangedFilesFirstThenCodeThenTests()
    {
        IdMention[] mentions =
        [
            new("R1.1", "tests/LoginTests.cs", 4, true),
            new("T1", "src/Form.cs", 9, false),
            new("R2", "src/Logout.cs", 2, false),
            new("R1.2", "src/Passkey.cs", 5, false),
        ];
        var (trace, items) = Setup(
            [new("T1", "src/Login.cs", 3, 0, At, "a"), new("T1", "src/Form.cs", 3, 0, At.AddMinutes(1), "b")],
            mentions);

        var files = VerifyPrompt.FilesFor([.. items.Where(i => i.Id == "R1.1")], trace, mentions);

        Assert.Equal(["src/Form.cs", "src/Login.cs", "tests/LoginTests.cs"], files.Select(f => f.Path));
        Assert.Equal([9], files[0].FocusLines);
        Assert.Empty(files[1].FocusLines);
        Assert.Equal([4], files[2].FocusLines);
    }

    [Fact]
    public void BuildListsItemsWithTheirTraceAndNumberedFiles()
    {
        IdMention[] mentions = [new("R1.1", "src/Login.cs", 2, false)];
        var (trace, items) = Setup([new("T1", "src/Login.cs", 3, 0, At, "a")], mentions);

        var prompt = VerifyPrompt.Build("auth", [items[0], items[2]], trace, [new VerifyFile("src/Login.cs", "class Login\n{ // R1.1\n}", [2])]);

        Assert.StartsWith(VerifyPrompt.InstructionText.TrimEnd(), prompt);
        Assert.Contains("# Spec: auth", prompt);
        Assert.Contains("- R1.1: With a password.\n  - Tasks: T1 Password form (done)\n  - Files changed: src/Login.cs\n  - Mentioned at: src/Login.cs:2\n", prompt);
        Assert.Contains("- R2: Sign out.\n  - Tasks: T2 Sign-out button\n", prompt);
        Assert.DoesNotContain("R1.2:", prompt);
        Assert.Contains("### File: src/Login.cs\n```\n1: class Login\n2: { // R1.1\n3: }\n```", prompt);
    }

    [Fact]
    public void BigFilesShrinkToTheirMentionsAndTheRestAreNamedAsLeftOut()
    {
        var (trace, items) = Setup([], []);
        var big = string.Join("\n", Enumerable.Range(1, 3000).Select(i => $"var line{i} = {i}; // padding padding padding"));

        var prompt = VerifyPrompt.Build("auth", items,
            trace,
            [
                new VerifyFile("src/Big.cs", big, [1500]),
                new VerifyFile("src/Other.cs", big, []),
            ]);

        Assert.True(prompt.Length <= VerifyPrompt.MaxPromptChars, $"{prompt.Length} chars");
        Assert.Contains("### File: src/Big.cs (lines around the mentions)", prompt);
        Assert.Contains("1500: var line1500", prompt);
        Assert.DoesNotContain("1400: var line1400", prompt);
        Assert.Contains("(Left out to keep the prompt short: src/Other.cs)", prompt);
    }

    private static readonly HashSet<string> Asked = new(["R1.1", "R2", "AC-1"], StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void ParsesAFencedAnswer()
    {
        const string output = """
            Here you go:
            ```json
            {"items":[
              {"id":"R1.1","verdict":"met","reason":"Login posts the password.","references":["src/Login.cs:12","./src/Form.cs"]},
              {"id":"r2","verdict":"not_met","reason":"No sign-out button.","references":[]},
              {"id":"AC-1","verdict":"unsure","reason":"Can't tell.","references":[]}
            ]}
            ```
            """;

        var result = VerifyResponseParser.Parse(output, Asked);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Dropped);
        Assert.Equal(AgentStatus.Met, result.Verdicts["R1.1"].Status);
        Assert.Equal("Login posts the password.", result.Verdicts["R1.1"].Reason);
        Assert.Equal(["src/Login.cs:12", "src/Form.cs"], result.Verdicts["R1.1"].References);
        Assert.Equal(AgentStatus.NotMet, result.Verdicts["R2"].Status);
        Assert.Equal("R2", result.Verdicts["R2"].Id);
        Assert.Equal(AgentStatus.Unsure, result.Verdicts["AC-1"].Status);
    }

    [Fact]
    public void DropsUnknownIdsVerdictsAndOutsideReferences()
    {
        const string output = """
            {"items":[
              {"id":"R9","verdict":"met","reason":"?","references":[]},
              {"id":"R1.1","verdict":"maybe","reason":"?","references":[]},
              {"id":"R2","verdict":"met","reason":"Ok.","references":["/etc/passwd:1","../other/A.cs:3","C:\\x\\A.cs","src/a/../B.cs:4"]},
              {"id":"R2","verdict":"not_met","reason":"Again.","references":[]}
            ]}
            """;

        var result = VerifyResponseParser.Parse(output, Asked);

        Assert.True(result.Succeeded);
        Assert.Equal(["R2"], result.Verdicts.Keys);
        Assert.Equal(["src/a/../B.cs:4"], result.Verdicts["R2"].References);
        Assert.Equal(6, result.Dropped.Count);
    }

    [Theory]
    [InlineData("I couldn't do it.", "The agent's answer had no JSON in it.")]
    [InlineData("{\"answer\":[]}", "The agent's answer had no \"items\" list.")]
    [InlineData("{\"items\":[{\"id\":\"R9\",\"verdict\":\"met\"}]}", "The agent's answer didn't judge any of the items.")]
    public void AnswersWithNothingUsableFail(string output, string error)
    {
        var result = VerifyResponseParser.Parse(output, Asked);

        Assert.False(result.Succeeded);
        Assert.Equal(error, result.Error);
        Assert.Empty(result.Verdicts);
    }

    [Fact]
    public void InvalidJsonFails()
    {
        var result = VerifyResponseParser.Parse("{\"items\":[{]}", Asked);

        Assert.False(result.Succeeded);
        Assert.StartsWith("The agent's answer wasn't valid JSON", result.Error);
    }
}
