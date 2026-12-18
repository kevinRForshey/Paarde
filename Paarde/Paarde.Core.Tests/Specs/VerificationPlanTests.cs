using Paarde.Core.Specs;
using Paarde.Core.SpecTodo;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T22 (R4.2, R4.6, R4.7, R4.10).
public sealed class VerificationPlanTests
{
    private const string Requirements = """
        # Requirements

        - **R1** Sign in.
          - **R1.1** With a password.
          - **R1.2** With a passkey.
        - **R2** Sign out.

        ## Acceptance criteria

        - **AC-1** A user signs in and out.
        """;

    private const string Tasks = """
        - [x] T1 Password form _(R1.1)_
        - [x] T2 Sign-out button _(R2)_
        """;

    private static readonly DateTimeOffset At = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<string, AgentVerdict> NoAgent = [];
    private static readonly Dictionary<string, UserVerdict> NoUser = [];

    private static IReadOnlyList<VerificationItem> Plan(
        IReadOnlyList<IdMention>? mentions = null,
        CheckRunSummary? checks = null,
        IReadOnlyList<TraceEntry>? entries = null,
        IReadOnlyDictionary<string, AgentVerdict>? agent = null,
        IReadOnlyDictionary<string, UserVerdict>? user = null,
        string requirements = Requirements)
    {
        var index = RequirementIndex.Parse(requirements);
        var tasks = SpecParser.Parse(Tasks);
        var trace = SpecTrace.Build(index, TraceabilityReport.Build(index, tasks), TaskIdAssigner.Assign(tasks), entries ?? [], mentions ?? []);
        return VerificationPlan.Build(index, trace, mentions ?? [], checks, agent ?? NoAgent, user ?? NoUser);
    }

    private static IdMention Test(string id, int line = 1) => new(id, "Auth.Tests/LoginTests.cs", line, true);

    private static CheckRunSummary Passed(DateTimeOffset at) => new(at, true, 2, 2);

    [Fact]
    public void ItemsAreTheLeavesAndAcceptanceCriteriaInDocumentOrder()
    {
        var items = Plan();

        Assert.Equal(["R1.1", "R1.2", "R2", "AC-1"], items.Select(i => i.Id));
        Assert.Equal("With a passkey.", items[1].Text);
        Assert.All(items, i => Assert.Equal(EvidenceKind.None, i.Evidence));
        Assert.All(items, i => Assert.True(i.IsOpen));
    }

    [Fact]
    public void WithNoIdsThereIsOneSpecItem()
    {
        var items = Plan(requirements: "# Requirements\n\nUsers can sign in.\n");

        var item = Assert.Single(items);
        Assert.Equal(VerificationPlan.SpecItemId, item.Id);
        Assert.Equal(EvidenceKind.None, item.Evidence);
    }

    [Fact]
    public void AcceptanceCriteriaAloneNeedNoSyntheticItem()
    {
        var items = Plan(requirements: "# Requirements\n\n- **AC-1** It works.\n- **AC-2** It's fast.\n");

        Assert.Equal(["AC-1", "AC-2"], items.Select(i => i.Id));
    }

    public static TheoryData<string, int, bool, int?, EvidenceKind, string?> TestedCases => new()
    {
        // case, check run minutes after At (-1: none), passed, newest apply minutes after At, expected, detail
        { "passing run, no applies", 10, true, null, EvidenceKind.Tested, "Mentioned in 1 test location; the last check run passed." },
        { "passing run after the apply", 10, true, 5, EvidenceKind.Tested, "Mentioned in 1 test location; the last check run passed." },
        { "passing run before the apply", 10, true, 20, EvidenceKind.None, "Tests mention it, but its code changed after the last check run." },
        { "failing run", 10, false, null, EvidenceKind.None, "Tests mention it, but the last check run didn't pass." },
        { "no run", -1, true, null, EvidenceKind.None, "Tests mention it, but the checks haven't run yet." },
    };

    [Theory]
    [MemberData(nameof(TestedCases))]
    public void TestedNeedsATestMentionAndAPassingRunAfterTheNewestApply(
        string @case, int runAt, bool passed, int? appliedAt, EvidenceKind expected, string? detail)
    {
        _ = @case;
        var items = Plan(
            mentions: [Test("R1.1", 7)],
            checks: runAt < 0 ? null : new CheckRunSummary(At.AddMinutes(runAt), passed, passed ? 2 : 1, 2),
            entries: appliedAt is { } a ? [new TraceEntry("T1", "src/Login.cs", 3, 0, At.AddMinutes(a), "x")] : []);

        var r11 = items[0];
        Assert.Equal(expected, r11.Evidence);
        Assert.Equal(detail, r11.Detail);
        Assert.Equal(["Auth.Tests/LoginTests.cs:7"], r11.References);
    }

    [Fact]
    public void ACodeMentionOrAParentsTestMentionIsNotTested()
    {
        var items = Plan(
            mentions: [new IdMention("R1.2", "src/Login.cs", 3, false), Test("R1"), Test("T1")],
            checks: Passed(At));

        Assert.All(items, i => Assert.Equal(EvidenceKind.None, i.Evidence));
        Assert.All(items, i => Assert.Null(i.Detail));
    }

    [Fact]
    public void AcceptanceCriteriaCanBeTested()
    {
        var items = Plan(mentions: [Test("AC-1")], checks: Passed(At));

        Assert.Equal(EvidenceKind.Tested, items.Single(i => i.Id == "AC-1").Evidence);
    }

    public static TheoryData<string, bool, AgentStatus?, bool?, EvidenceKind> PrecedenceCases => new()
    {
        // case, tested, agent, user (true = signed off), expected
        { "nothing", false, null, null, EvidenceKind.None },
        { "agent met", false, AgentStatus.Met, null, EvidenceKind.AgentMet },
        { "agent not met", false, AgentStatus.NotMet, null, EvidenceKind.AgentNotMet },
        { "agent unsure", false, AgentStatus.Unsure, null, EvidenceKind.None },
        { "tested beats agent not met", true, AgentStatus.NotMet, null, EvidenceKind.Tested },
        { "user not met beats tested", true, null, false, EvidenceKind.UserNotMet },
        { "user sign-off beats agent not met", false, AgentStatus.NotMet, true, EvidenceKind.SignedOff },
        { "user not met beats agent met", false, AgentStatus.Met, false, EvidenceKind.UserNotMet },
    };

    [Theory]
    [MemberData(nameof(PrecedenceCases))]
    public void UserBeatsTestedBeatsAgent(string @case, bool tested, AgentStatus? agent, bool? user, EvidenceKind expected)
    {
        _ = @case;
        var items = Plan(
            mentions: tested ? [Test("R2")] : [],
            checks: Passed(At),
            agent: agent is { } a ? new Dictionary<string, AgentVerdict> { ["R2"] = new("R2", a, "Because.", ["src/Logout.cs:4"]) } : null,
            user: user is { } u ? new Dictionary<string, UserVerdict> { ["R2"] = new("R2", u, "Checked by hand.") } : null);

        Assert.Equal(expected, items.Single(i => i.Id == "R2").Evidence);
    }

    [Fact]
    public void DetailsCarryTheReasonOrNote()
    {
        var items = Plan(
            agent: new Dictionary<string, AgentVerdict>
            {
                ["R1.1"] = new("R1.1", AgentStatus.Met, "Login posts the password.", ["src/Login.cs:12"]),
                ["R1.2"] = new("R1.2", AgentStatus.Unsure, "No passkey code found.", []),
            },
            user: new Dictionary<string, UserVerdict> { ["R2"] = new("R2", true, "  ") });

        Assert.Equal("Login posts the password.", items[0].Detail);
        Assert.Equal(["src/Login.cs:12"], items[0].References);
        Assert.Equal("The agent is unsure: No passkey code found.", items[1].Detail);
        Assert.Null(items[2].Detail);
    }

    [Fact]
    public void TheSpecItemTakesVerdictsButIsNeverTested()
    {
        var user = new Dictionary<string, UserVerdict> { [VerificationPlan.SpecItemId] = new(VerificationPlan.SpecItemId, true, null) };

        var items = Plan(requirements: "# Requirements\n", mentions: [Test("Spec")], checks: Passed(At), user: user);

        Assert.Equal(EvidenceKind.SignedOff, Assert.Single(items).Evidence);
    }

    private static VerificationItem Item(string id, EvidenceKind evidence, string? detail = null) => new(id, id, evidence, detail, []);

    public static TheoryData<string, VerificationItem[], bool, string?> CloseCases => new()
    {
        { "all verified", [Item("R1", EvidenceKind.Tested), Item("R2", EvidenceKind.SignedOff), Item("R3", EvidenceKind.AgentMet)], false, null },
        { "one open", [Item("R1", EvidenceKind.Tested), Item("R2", EvidenceKind.None)], false, "R2 isn't verified yet." },
        { "several open", [Item("R1", EvidenceKind.AgentNotMet), Item("R2", EvidenceKind.None), Item("R3", EvidenceKind.UserNotMet, "No.")], false,
            "3 items aren't verified yet: R1, R2, R3." },
        {
            "more than five open",
            [.. Enumerable.Range(1, 7).Select(i => Item($"R{i}", EvidenceKind.None))], false,
            "7 items aren't verified yet: R1, R2, R3, R4, R5 and 2 more."
        },
        { "exceptions need notes", [Item("R1", EvidenceKind.None), Item("R2", EvidenceKind.AgentNotMet)], true, "Add a note to each exception: R1, R2." },
        { "a user's not met note counts", [Item("R1", EvidenceKind.UserNotMet, "Deferred to v2.")], true, null },
        { "all verified with exceptions", [Item("R1", EvidenceKind.Tested)], true, null },
    };

    [Theory]
    [MemberData(nameof(CloseCases))]
    public void CloseIsBlockedByOpenItemsUnlessEachExceptionHasANote(string @case, VerificationItem[] items, bool withExceptions, string? expected)
    {
        _ = @case;
        Assert.Equal(expected, VerificationPlan.CloseBlockedReason(items, withExceptions));
    }

    [Fact]
    public void ExceptionNotesUnblockClosingWithExceptions()
    {
        VerificationItem[] items = [Item("R1", EvidenceKind.None), Item("R2", EvidenceKind.AgentNotMet)];
        var notes = new Dictionary<string, string> { ["R1"] = "Manual only.", ["R2"] = " " };

        Assert.Equal("Add a note to each exception: R2.", VerificationPlan.CloseBlockedReason(items, true, notes));
        notes["R2"] = "Out of scope.";
        Assert.Null(VerificationPlan.CloseBlockedReason(items, true, notes));
        Assert.Equal("2 items aren't verified yet: R1, R2.", VerificationPlan.CloseBlockedReason(items, false, notes));
    }
}
