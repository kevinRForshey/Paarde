using Paarde.Core.Specs;
using Paarde.Core.Tests.TestSupport;

namespace Paarde.Core.Tests.Specs;

// specs/sdd-workflow T3, T4.
public class SpecStatusFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PaardeTests_").FullName;

    public void Dispose() => TempDirectory.Delete(_dir);

    [Fact]
    public void HashIgnoresLineEndingsAndTrailingWhitespace()
    {
        var lf = SpecContentHash.Compute("# A\n\n- [ ] x\n");

        Assert.Equal(lf, SpecContentHash.Compute("# A\r\n\r\n- [ ] x\r\n"));
        Assert.Equal(lf, SpecContentHash.Compute("# A\r\r- [ ] x"));
        Assert.Equal(lf, SpecContentHash.Compute("# A\n\n- [ ] x \n\n\t"));
        Assert.NotEqual(lf, SpecContentHash.Compute("# A\n\n- [x] x\n"));
        Assert.Matches("^[0-9a-f]{64}$", lf);
    }

    [Fact]
    public void TasksHashIgnoresTickedBoxes()
    {
        const string open = "# T\n- [ ] a\n  * [ ] b\n1. [ ] c\n";
        var ticked = "# T\n- [x] a\n  * [X] b\n1. [x] c\n";

        Assert.Equal(SpecContentHash.ComputeFor(SpecPhase.Tasks, open), SpecContentHash.ComputeFor(SpecPhase.Tasks, ticked));
        Assert.NotEqual(SpecContentHash.ComputeFor(SpecPhase.Design, open), SpecContentHash.ComputeFor(SpecPhase.Design, ticked));
        Assert.NotEqual(SpecContentHash.ComputeFor(SpecPhase.Tasks, open), SpecContentHash.ComputeFor(SpecPhase.Tasks, open + "- [ ] d\n"));
    }

    [Fact]
    public void RoundTripsApprovals()
    {
        var approvedAt = new DateTimeOffset(2026, 12, 8, 14, 3, 0, TimeSpan.Zero);
        var status = new SpecStatus { Kind = SpecKind.Quick };
        status.SetApproval(SpecPhase.Tasks, new PhaseApproval(approvedAt, "abc"));
        status.SetApproval(SpecPhase.Design, null);

        SpecStatusFile.Write(_dir, status);
        var read = SpecStatusFile.Read(_dir);

        Assert.True(read.Exists);
        Assert.Equal(SpecKind.Quick, read.Kind);
        Assert.Equal(new PhaseApproval(approvedAt, "abc"), read.GetApproval(SpecPhase.Tasks));
        Assert.Null(read.GetApproval(SpecPhase.Design));
        Assert.Null(read.GetApproval(SpecPhase.Requirements));
        Assert.False(File.Exists(SpecStatusFile.PathIn(_dir) + ".tmp"));
    }

    [Fact]
    public void WritesTheDocumentedFormat()
    {
        var status = new SpecStatus();
        status.SetApproval(SpecPhase.Requirements, new PhaseApproval(DateTimeOffset.UnixEpoch, "h"));

        SpecStatusFile.Write(_dir, status);
        var json = File.ReadAllText(SpecStatusFile.PathIn(_dir));

        Assert.Contains("\"version\": 1", json);
        Assert.Contains("\"kind\": \"full\"", json);
        Assert.Contains("\"requirements\": {", json);
        Assert.Contains("\"approvedAt\":", json);
        Assert.Contains("\"sha256\": \"h\"", json);
        Assert.DoesNotContain("exists", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingFileReadsAsNothingApproved()
    {
        var read = SpecStatusFile.Read(_dir);

        Assert.False(read.Exists);
        Assert.Equal(SpecKind.Full, read.Kind);
        Assert.Empty(read.Phases);
    }

    // specs/straight-to-prompt T1.1: a quick spec stays quick after a save and a reload.
    [Fact]
    public void QuickKindSurvivesSaveAndReload()
    {
        var status = new SpecStatus { Kind = SpecKind.Quick };
        status.SetApproval(SpecPhase.Tasks, new PhaseApproval(DateTimeOffset.UnixEpoch, "t"));

        SpecStatusFile.Write(_dir, status);
        var json = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        var read = SpecStatusFile.Read(_dir);

        Assert.Contains("\"kind\": \"quick\"", json);
        Assert.True(read.Exists);
        Assert.Equal(SpecKind.Quick, read.Kind);
    }

    // specs/straight-to-prompt T1.1: a spec.json written before the kind field existed still
    // loads as a full spec. This is a real file (Exists is true), unlike the missing-file case,
    // so its approvals must be kept too.
    [Fact]
    public void OldFileWithoutKindLoadsAsFull()
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), """
            {
              "version": 1,
              "phases": { "requirements": { "approvedAt": "2026-12-08T14:03:00Z", "sha256": "r" } }
            }
            """);

        var read = SpecStatusFile.Read(_dir);

        Assert.True(read.Exists);
        Assert.Equal(SpecKind.Full, read.Kind);
        Assert.Equal("r", read.GetApproval(SpecPhase.Requirements)?.Sha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n")]
    [InlineData("{ not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"kind\": \"sideways\"}")]
    public void EmptyOrCorruptFileReadsAsNothingApproved(string content)
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), content);

        var read = SpecStatusFile.Read(_dir);

        Assert.False(read.Exists);
        Assert.Empty(read.Phases);
    }

    [Fact]
    public void UnreadableFolderReadsAsNothingApproved() =>
        Assert.False(SpecStatusFile.Read(Path.Combine(_dir, "no", "such")).Exists);

    [Fact]
    public void UnknownVersionAndFieldsReadBestEffort()
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), """
            {
              "version": 7,
              "kind": "QUICK",
              "owner": "someone",
              "phases": { "Tasks": { "approvedAt": "2026-12-08T14:03:00Z", "sha256": "x" }, "design": null }
            }
            """);

        var read = SpecStatusFile.Read(_dir);

        Assert.True(read.Exists);
        Assert.Equal(7, read.Version);
        Assert.Equal(SpecKind.Quick, read.Kind);
        Assert.Equal("x", read.GetApproval(SpecPhase.Tasks)?.Sha256);
    }

    [Fact]
    public void SingleDocumentKindIsNeverReadBack()
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), "{\"kind\": \"singleDocument\"}");

        Assert.Equal(SpecKind.Full, SpecStatusFile.Read(_dir).Kind);
    }

    [Fact]
    public void WriteResetsTheVersionAndOverwrites()
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), "{\"version\": 7}");
        var status = SpecStatusFile.Read(_dir);

        SpecStatusFile.Write(_dir, status);

        Assert.Equal(SpecStatus.CurrentVersion, SpecStatusFile.Read(_dir).Version);
    }

    [Fact]
    public void PhaseKeysAreCamelCase()
    {
        Assert.Equal("requirements", SpecStatus.Key(SpecPhase.Requirements));
        Assert.Equal("tasks", SpecStatus.Key(SpecPhase.Tasks));
    }

    // specs/spec-closed-loop T7 (NFR-3): a spec.json written before requirement hashes existed reads
    // with none, and writes back without them.
    [Fact]
    public void VersionOneFileWithoutRequirementHashesRoundTrips()
    {
        const string old = """
            {
              "version": 1,
              "kind": "full",
              "phases": {
                "requirements": { "approvedAt": "2026-12-08T14:03:00+00:00", "sha256": "abc" }
              }
            }
            """;
        File.WriteAllText(SpecStatusFile.PathIn(_dir), old);

        var status = SpecStatusFile.Read(_dir);
        Assert.True(status.Exists);
        Assert.Null(status.RequirementHashes);
        Assert.Null(status.RequirementTexts);
        Assert.NotNull(status.GetApproval(SpecPhase.Requirements));

        SpecStatusFile.Write(_dir, status);
        var written = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        Assert.DoesNotContain("requirementHashes", written);
        Assert.DoesNotContain("requirementTexts", written);
    }

    [Fact]
    public void RequirementMapsKeepTheirIdsAsWritten()
    {
        var status = new SpecStatus
        {
            RequirementHashes = new() { ["R1.1"] = "h1", ["AC-2"] = "h2", ["NFR-3"] = "h3" },
            RequirementTexts = new() { ["R1.1"] = "Show the rows." },
        };

        SpecStatusFile.Write(_dir, status);
        var written = File.ReadAllText(SpecStatusFile.PathIn(_dir));
        Assert.Contains("\"R1.1\": \"h1\"", written);
        Assert.Contains("\"AC-2\"", written);
        Assert.Contains("\"NFR-3\"", written);

        var read = SpecStatusFile.Read(_dir);
        Assert.Equal("h2", read.RequirementHashes!["AC-2"]);
        Assert.Equal("h1", read.RequirementHashes["r1.1"]); // looked up case-insensitively
        Assert.Equal("Show the rows.", read.RequirementTexts!["R1.1"]);
    }

    [Fact]
    public void UnknownFieldsSurviveARewrite()
    {
        File.WriteAllText(SpecStatusFile.PathIn(_dir), """
            {
              "version": 1,
              "kind": "full",
              "phases": {},
              "futureThing": { "Keep": ["me", 2] },
              "flag": true
            }
            """);

        var status = SpecStatusFile.Read(_dir);
        status.SetApproval(SpecPhase.Design, new PhaseApproval(DateTimeOffset.UnixEpoch, "d"));
        SpecStatusFile.Write(_dir, status);

        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(SpecStatusFile.PathIn(_dir)));
        var root = json.RootElement;
        Assert.Equal("me", root.GetProperty("futureThing").GetProperty("Keep")[0].GetString());
        Assert.True(root.GetProperty("flag").GetBoolean());
        Assert.Equal("d", root.GetProperty("phases").GetProperty("design").GetProperty("sha256").GetString());
    }
}
