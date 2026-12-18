using Paarde.Core.Specs;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T24 (R4.7, R4.8, R4.9, NFR-4).
public sealed class SpecCloseTests : IDisposable
{
    private const string Requirements = "# Requirements\n\n- **R1** Sign in.\n- **R2** Sign out.\n";

    private static readonly DateTimeOffset At = new(2026, 12, 18, 9, 30, 0, TimeSpan.FromHours(1));

    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;

    public void Dispose() => TempDirectory.Delete(_dir);

    private SpecFolder Spec(string? requirements = Requirements, string? tasks = "- [x] T1 Sign in _(R1)_\n")
    {
        if (requirements is not null)
        {
            File.WriteAllText(Path.Combine(_dir, SpecFolder.RequirementsFileName), requirements);
        }

        if (tasks is not null)
        {
            File.WriteAllText(Path.Combine(_dir, SpecFolder.TasksFileName), tasks);
        }

        return SpecFolder.ForFolder(_dir);
    }

    private static VerificationRecord Record(SpecVerdict verdict = SpecVerdict.Done, Dictionary<string, string>? notes = null) => new(
        "auth",
        At,
        verdict,
        [
            new VerificationItem("R1", "Sign in.", EvidenceKind.Tested, "Mentioned in 1 test location; the last check run passed.", ["tests/A.cs:3"]),
            new VerificationItem("R2", "Sign out | log out.", verdict == SpecVerdict.Done ? EvidenceKind.SignedOff : EvidenceKind.None,
                verdict == SpecVerdict.Done ? "Checked by hand." : null, []),
        ],
        notes ?? [],
        new CheckRunSummary(At.AddMinutes(-5), true, 3, 3),
        "run-42");

    [Fact]
    public void MarkdownIsDeterministicAndReadable()
    {
        var text = VerificationMarkdown.Render(Record());

        Assert.Equal(
            """
            # Verification — auth

            - **Verdict:** Done ✓
            - **Closed:** 2026-12-18 08:30 UTC
            - **Checks:** 3 of 3 passed, 2026-12-18 08:25 UTC
            - **Agent run:** run-42

            | ID | Item | Evidence | Detail |
            |---|---|---|---|
            | R1 | Sign in. | Tested | Mentioned in 1 test location; the last check run passed. (tests/A.cs:3) |
            | R2 | Sign out \| log out. | Signed off | Checked by hand. |

            _Tested is based on the last check run passing as a whole, after the item's last traced change._

            """.ReplaceLineEndings("\n"),
            text);
        Assert.Equal(text, VerificationMarkdown.Render(Record()));
    }

    [Fact]
    public void MarkdownShowsExceptionsAndNoRun()
    {
        var record = Record(SpecVerdict.DoneWithExceptions, new() { ["R2"] = "Deferred to v2." }) with { LastChecks = null, AgentRunId = null };

        var text = VerificationMarkdown.Render(record);

        Assert.Contains("- **Verdict:** Done with exceptions\n", text);
        Assert.Contains("- **Checks:** not run\n", text);
        Assert.DoesNotContain("Agent run", text);
        Assert.Contains("| R2 | Sign out \\| log out. | No evidence | Exception: Deferred to v2. |\n", text);
    }

    [Fact]
    public void CloseWritesTheMarkdownAndTheVerificationBlock()
    {
        var spec = Spec();
        var status = new SpecStatus();

        SpecCloseService.Close(spec, status, Record(SpecVerdict.DoneWithExceptions, new() { ["R2"] = " Deferred. ", ["R1"] = "ignored: R1 isn't open" }));

        Assert.Equal(VerificationMarkdown.Render(Record(SpecVerdict.DoneWithExceptions, new() { ["R2"] = " Deferred. ", ["R1"] = "ignored: R1 isn't open" })),
            File.ReadAllText(Path.Combine(_dir, VerificationMarkdown.FileName)));
        var json = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        Assert.Contains("\"verdict\": \"doneWithExceptions\"", json);
        Assert.Contains("\"R2\": \"Deferred.\"", json);
        Assert.DoesNotContain("\"R1\"", json);

        var read = SpecStatusFile.Read(_dir).Verification!;
        Assert.True(read.IsClosed);
        Assert.Equal(At, read.ClosedAt);
        Assert.Equal(SpecVerdict.DoneWithExceptions, read.Verdict);
        Assert.Equal(SpecContentHash.ComputeFor(SpecPhase.Requirements, Requirements), read.RequirementsSha256);
    }

    [Fact]
    public void UserVerdictsKeepTheirIdsAndSurviveAClose()
    {
        var spec = Spec();
        var status = new SpecStatus();

        SpecCloseService.SetUserVerdict(spec, status, "R1.2", new UserVerdict("R1.2", true, "Checked by hand"));
        SpecCloseService.SetUserVerdict(spec, status, "AC-1", new UserVerdict("AC-1", false, "  "));
        SpecCloseService.SetUserVerdict(spec, status, "R2", new UserVerdict("R2", true, null));
        SpecCloseService.SetUserVerdict(spec, status, "R2", null);
        SpecCloseService.Close(spec, status, Record());

        var json = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        Assert.Contains("\"R1.2\": {", json);
        Assert.Contains("\"AC-1\": {", json);
        var verdicts = SpecStatusFile.Read(_dir).Verification!.UserVerdictsById();
        Assert.Equal(["AC-1", "R1.2"], verdicts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new UserVerdict("R1.2", true, "Checked by hand"), verdicts["r1.2"]);
        Assert.Equal(new UserVerdict("AC-1", false, null), verdicts["AC-1"]);
    }

    [Fact]
    public void ClearingTheLastVerdictDropsTheMap()
    {
        var spec = Spec();
        var status = new SpecStatus();

        SpecCloseService.SetUserVerdict(spec, status, "R1", new UserVerdict("R1", true, null));
        SpecCloseService.SetUserVerdict(spec, status, "R1", null);

        Assert.DoesNotContain("userVerdicts", File.ReadAllText(SpecStatusFile.PathIn(_dir)));
    }

    [Fact]
    public void UnknownVerificationFieldsSurviveARewrite()
    {
        Spec();
        File.WriteAllText(SpecStatusFile.PathIn(_dir), """
            {"version":1,"kind":"full","phases":{},"verification":{"futureField":[1,2],"userVerdicts":{"R1":{"met":true}}}}
            """);
        var status = SpecStatusFile.Read(_dir);

        SpecCloseService.Close(SpecFolder.ForFolder(_dir), status, Record());

        var json = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        Assert.Contains("\"futureField\"", json);
        Assert.True(SpecStatusFile.Read(_dir).Verification!.UserVerdictsById()["R1"].Met);
    }

    [Fact]
    public void GateIsDoneAfterACloseAndReopensWhenRequirementsChange()
    {
        var spec = Spec();
        var status = new SpecStatus { Kind = SpecKind.Full };
        Assert.Equal(SpecClosure.Open, SpecGate.Evaluate(spec, status).Closure);

        SpecCloseService.Close(spec, status, Record());
        Assert.Equal(SpecClosure.Done, SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).Closure);
        Assert.True(SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).IsClosed);

        // Re-wrapping line endings isn't a change; new wording is.
        File.WriteAllText(spec.RequirementsPath, Requirements.Replace("\n", "\r\n") + "\n\n");
        Assert.Equal(SpecClosure.Done, SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).Closure);
        File.WriteAllText(spec.RequirementsPath, Requirements.Replace("Sign out.", "Sign out everywhere."));
        var reopened = SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir));
        Assert.Equal(SpecClosure.Reopened, reopened.Closure);
        Assert.False(reopened.IsClosed);
        Assert.True(File.Exists(Path.Combine(_dir, VerificationMarkdown.FileName)));
    }

    [Fact]
    public void AQuickSpecClosesOnItsTasksAndTickingDoesntReopenIt()
    {
        var spec = Spec(requirements: null, tasks: "- [ ] T1 Sign in\n");
        var status = new SpecStatus { Kind = SpecKind.Quick };

        SpecCloseService.Close(spec, status, Record(SpecVerdict.DoneWithExceptions, new() { ["R2"] = "Later." }));
        Assert.Equal(SpecClosure.DoneWithExceptions, SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).Closure);

        File.WriteAllText(spec.TasksPath, "- [x] T1 Sign in\n");
        Assert.Equal(SpecClosure.DoneWithExceptions, SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).Closure);
        File.WriteAllText(spec.TasksPath, "- [x] T1 Sign in\n- [ ] T2 Sign out\n");
        Assert.Equal(SpecClosure.Reopened, SpecGate.Evaluate(spec, SpecStatusFile.Read(_dir)).Closure);
    }

    [Fact]
    public void ASingleDocumentCantBeClosed()
    {
        var path = Path.Combine(_dir, "TODO.md");
        File.WriteAllText(path, "- [x] Done\n");

        Assert.Throws<InvalidOperationException>(() =>
            SpecCloseService.Close(SpecFolder.ForDocument("TODO", path), new SpecStatus(), Record()));
    }
}
