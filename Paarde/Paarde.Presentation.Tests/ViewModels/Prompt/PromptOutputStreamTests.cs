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
        _sut.StartRetry();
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
        _sut.StartRetry();
        _sut.Reset();
        Assert.True(_sut.Append("y"));
        Assert.Equal(("y", 0), _sut.TakePending());
    }

    [Fact]
    public void ReadableText_IsNullUntilTheFieldArrives_ThenGrowsWithIt()
    {
        Assert.Null(_sut.ReadableText("{\"tuto", 0));
        Assert.Equal("Hel", _sut.ReadableText("{\"tutorial\": \"Hel", 0));
        Assert.Equal("Hello\nworld", _sut.ReadableText("{\"tutorial\": \"Hello\\nworld\"}", 0));
    }

    [Fact]
    public void ReadableText_ForARetry_SearchesOnlyTheRetrysOutput()
    {
        const string First = "{\"answer\": \"one\"}";
        Assert.Equal("one", _sut.ReadableText(First, 0));

        Assert.Null(_sut.ReadableText(First + "{\"answ", First.Length));
        Assert.Equal("two", _sut.ReadableText(First + "{\"answer\": \"two\"}", First.Length));
    }
}
