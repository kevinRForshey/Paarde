using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public sealed class LiveTranscriptTests
{
    private const string Draft =
        "I'll look at the existing specs first." +
        "{\"responseType\":\"development\",\"tutorial\":\"Drafts the requirements.\",\"files\":[" +
        "{\"path\":\"specs/todo/requirements.md\",\"content\":\"# Requirements\\n\\n- **R1** Add a \\\"todo\\\"\",\"steps\":[{\"title\":\"Hidden\",\"snippet\":\"hidden\"}]}]}";

    private const string DraftShown =
        "I'll look at the existing specs first.\n\n" +
        "Drafts the requirements.\n\n" +
        "── specs/todo/requirements.md ──\n" +
        "# Requirements\n\n- **R1** Add a \"todo\"\n\n";

    private readonly LiveTranscript _sut = new();

    [Fact]
    public void Answer_ShowsTheNarrationTutorialAndEachFilesContent_NotTheJson()
    {
        _sut.Append(Draft);

        Assert.Equal(DraftShown, _sut.ToString());
    }

    [Fact]
    public void Answer_SplitIntoSingleCharacters_ReadsTheSameAsInOnePiece()
    {
        foreach (var c in Draft)
        {
            _sut.Append(c.ToString());
        }

        Assert.Equal(DraftShown, _sut.ToString());
    }

    [Fact]
    public void Content_ShowsAsItArrives_BeforeTheAnswerIsComplete()
    {
        _sut.Append("{\"responseType\":\"development\",\"tutorial\":\"T\",\"files\":[{\"path\":\"a.md\",\"content\":\"# Ti");

        Assert.EndsWith("── a.md ──\n# Ti", _sut.ToString());
    }

    [Fact]
    public void BracesInWhatTheAgentSays_AreShownAsText()
    {
        _sut.Append("Use {name} or { \"x\": 1 } here.");

        Assert.Equal("Use {name} or { \"x\": 1 } here.", _sut.ToString());
    }

    [Fact]
    public void AnUnfinishedBrace_IsShownWhileItCouldStillBeText()
    {
        _sut.Append("Step {");

        Assert.Equal("Step {", _sut.ToString());
    }

    [Fact]
    public void ToolCalls_GetALineOfTheirOwn()
    {
        _sut.Append("Reading the code.");
        _sut.AppendActivity("Read Foo.cs");
        _sut.AppendActivity("Grep TODO");
        _sut.Append("Done.");

        Assert.Equal("Reading the code.\n› Read Foo.cs\n› Grep TODO\nDone.", _sut.ToString());
    }

    [Fact]
    public void ACodeFenceBeforeTheAnswer_IsDropped()
    {
        _sut.Append("Here it is:\n```json\n{\"answer\":\"42\"}");

        Assert.Equal("Here it is:\n\n42\n\n", _sut.ToString());
    }

    [Fact]
    public void Edits_ShowTheReplacementText_NotTheSearchText()
    {
        _sut.Append("{\"responseType\":\"development\",\"tutorial\":\"T\",\"files\":[{\"path\":\"a.cs\",\"edits\":[" +
                    "{\"title\":\"x\",\"search\":\"old one\",\"replace\":\"new one\"},{\"search\":\"old two\",\"replace\":\"new two\"}]}]}");

        var shown = _sut.ToString();
        Assert.Contains("new one\nnew two", shown);
        Assert.DoesNotContain("old", shown);
    }

    [Fact]
    public void Escapes_AreDecoded()
    {
        _sut.Append("{\"answer\":\"tab\\there, caf\\u00e9, slash \\/ and \\\\\"}");

        Assert.Equal("tab\there, café, slash / and \\\n\n", _sut.ToString());
    }

    [Fact]
    public void Retry_AddsTheNoteAndReadsTheNewAnswerFromScratch()
    {
        _sut.Append("{\"responseType\":\"development\",\"tuto");
        _sut.BeginRetry("(again)");
        _sut.Append("{\"answer\":\"two\"}");

        Assert.Equal("(again)\n\ntwo\n\n", _sut.ToString());
    }

    [Fact]
    public void Tail_KeepsTheEndFromALineBreak()
    {
        _sut.Append(string.Concat(Enumerable.Range(0, 100).Select(i => $"line {i}\n")));

        var tail = _sut.Tail(40);

        Assert.StartsWith("…\nline 9", tail);
        Assert.EndsWith("line 99\n", tail);
        Assert.True(tail.Length <= 42);
    }
}
