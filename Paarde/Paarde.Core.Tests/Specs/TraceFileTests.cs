using Paarde.Core.Specs;

namespace Paarde.Core.Tests.Specs;

// specs/spec-closed-loop T15 (R2.2, NFR-4).
public sealed class TraceFileTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("paarde-trace-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static TraceEntry Entry(string task, string path, int minutes = 0, string apply = "a1") =>
        new(task, path, 3, 1, Noon.AddMinutes(minutes), apply);

    [Fact]
    public void OutputIsDeterministicWhateverTheInputOrder()
    {
        TraceEntry[] entries =
        [
            Entry("T10", "src/B.cs"),
            Entry("T2", "src/B.cs", 5),
            Entry("T2", "src/A.cs"),
            Entry("T2", "src/B.cs", 1),
        ];

        var forward = TraceFile.Serialize(entries);
        Assert.Equal(forward, TraceFile.Serialize(entries.Reverse()));
        Assert.Equal(
            ["T2 src/A.cs", "T2 src/B.cs", "T2 src/B.cs", "T10 src/B.cs"],
            TraceFile.Parse(forward).Select(e => $"{e.TaskId} {e.Path}"));
        Assert.Equal(Noon.AddMinutes(1), TraceFile.Parse(forward)[1].At);
    }

    [Fact]
    public void WritesTheDocumentedShapeWithUnixLineEndings()
    {
        var text = TraceFile.Serialize([new TraceEntry("T3", @"src\Foo.cs", 4, 2, new DateTimeOffset(2026, 12, 18, 13, 0, 0, TimeSpan.FromHours(1)), "apply-1")]);

        Assert.DoesNotContain("\r", text);
        Assert.EndsWith("}\n", text);
        Assert.Equal(
            """
            {
              "version": 1,
              "entries": [
                {
                  "taskId": "T3",
                  "path": "src/Foo.cs",
                  "added": 4,
                  "removed": 2,
                  "at": "2026-12-18T12:00:00+00:00",
                  "applyId": "apply-1"
                }
              ]
            }

            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public void RoundTripsThroughTheSpecFolder()
    {
        TraceFile.Write(_folder, [Entry("T1", "./a.cs"), Entry("R1", "b.cs", apply: "a2")]);

        var read = TraceFile.Read(_folder);

        Assert.Equal([Entry("R1", "b.cs", apply: "a2"), Entry("T1", "a.cs")], read);
    }

    [Fact]
    public void WritingNoEntriesRemovesTheFile()
    {
        TraceFile.Write(_folder, [Entry("T1", "a.cs")]);
        TraceFile.Write(_folder, []);

        Assert.False(File.Exists(TraceFile.PathIn(_folder)));
        Assert.Empty(TraceFile.Read(_folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"entries":[{"taskId":"","path":"a.cs"},{"taskId":"T1"}]}""")]
    public void BadOrEmptyFilesReadAsNoEntries(string text) => Assert.Empty(TraceFile.Parse(text));

    [Fact]
    public void UnknownFieldsAreIgnored() =>
        Assert.Single(TraceFile.Parse("""{"version":2,"extra":true,"entries":[{"taskId":"T1","path":"a.cs","new":1}]}"""));

    [Theory]
    [InlineData("T2", "T10", -1)]
    [InlineData("R1.2", "R1.10", -1)]
    [InlineData("R1", "R1.1", -1)]
    [InlineData("NFR-2", "NFR-10", -1)]
    [InlineData("T02", "T2", -1)]
    [InlineData("T3", "T3", 0)]
    [InlineData("AC-1", "T1", -1)]
    public void SpecIdsSortAsPeopleReadThem(string x, string y, int expected)
    {
        Assert.Equal(expected, Math.Sign(SpecIdOrder.Compare(x, y)));
        Assert.Equal(-expected, Math.Sign(SpecIdOrder.Compare(y, x)));
    }
}
