using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public sealed class PromptOutputStreamTests
{
    private readonly PromptOutputStream _sut = new();

    [Fact]
    public void Append_AsksForOneFlush_UntilThePendingTextIsTaken()
    {
        Assert.True(_sut.Append("a"));
        Assert.False(_sut.Append("b"));

        Assert.Equal(("ab", 0), _sut.TakePending());
        Assert.Equal((string.Empty, 0), _sut.TakePending());
        Assert.True(_sut.Append("c"));
    }

    [Fact]
    public void StartRetry_MarksWhereTheRetryBegins()
    {
        _sut.Append("first");
        _sut.TakePending();
        _sut.StartRetry("again");
        _sut.Append("second");

        Assert.Equal(("second", 5), _sut.TakePending());
    }

    [Fact]
    public void DiscardAndReset_DropPendingText()
    {
        _sut.Append("x");
        _sut.Discard();
        Assert.Equal((string.Empty, 0), _sut.TakePending());

        _sut.Append("abc");
        _sut.StartRetry("again");
        _sut.Reset();
        Assert.True(_sut.Append("y"));
        Assert.Equal(("y", 0), _sut.TakePending());
    }

    [Fact]
    public void Transcript_PutsAToolCallBetweenTheTextAroundIt_AndAsksForAFlush()
    {
        Assert.True(_sut.Append("Looking."));
        _sut.TakePending();

        Assert.True(_sut.AppendActivity("Read Foo.cs"));
        Assert.False(_sut.Append("Found it."));

        Assert.Equal("Looking.\n› Read Foo.cs\nFound it.", _sut.TranscriptTail(1000));
    }

    [Fact]
    public void Reset_ClearsTheTranscript()
    {
        _sut.Append("old run");
        _sut.Reset();

        Assert.Equal(string.Empty, _sut.TranscriptTail(1000));
    }
}
