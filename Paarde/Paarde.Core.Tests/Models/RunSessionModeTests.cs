using Newtonsoft.Json;
using Paarde.Core.Models;
using Xunit;

namespace Paarde.Core.Tests.Models;

// specs/code-mode T2 (R5.7): RunSession records its work mode, and session files written before
// the field existed still read, as Spec-mode sessions.
public class RunSessionModeTests
{
    // A session file as saved before Code mode: no "Mode" property at all.
    private const string LegacySessionJson = """
        {
          "Id": "abc123",
          "StartedAt": "2026-11-01T10:00:00+00:00",
          "WorkingDirectoryPath": "/repo",
          "Prompt": "full prompt",
          "RawOutput": "raw",
          "Tutorial": "tutorial",
          "Files": [],
          "ApplyLog": [],
          "UserPromptText": "do the thing",
          "Kind": 0
        }
        """;

    [Fact]
    public void ExistingSessionFileWithoutMode_ReadsAsSpec()
    {
        var session = JsonConvert.DeserializeObject<RunSession>(LegacySessionJson);

        Assert.NotNull(session);
        Assert.Equal(WorkMode.Spec, session!.Mode);
        Assert.Equal("abc123", session.Id);
        Assert.Equal("do the thing", session.UserPromptText);
        Assert.Equal(RunKind.Build, session.Kind);
    }

    [Fact]
    public void CodeModeSession_RoundTrips()
    {
        var original = NewSession() with { Mode = WorkMode.Code };

        var json = JsonConvert.SerializeObject(original);
        var restored = JsonConvert.DeserializeObject<RunSession>(json);

        Assert.NotNull(restored);
        Assert.Equal(WorkMode.Code, restored!.Mode);
    }

    [Fact]
    public void NewSession_DefaultsToSpec()
    {
        Assert.Equal(WorkMode.Spec, NewSession().Mode);
        Assert.Equal(WorkMode.Spec, default(WorkMode));
    }

    private static RunSession NewSession() => new(
        Id: "id",
        StartedAt: DateTimeOffset.UnixEpoch,
        WorkingDirectoryPath: "/repo",
        Prompt: "p",
        RawOutput: "r",
        Tutorial: "t",
        Files: Array.Empty<RunSessionFile>(),
        ApplyLog: Array.Empty<ApplyHistoryEntry>());
}
