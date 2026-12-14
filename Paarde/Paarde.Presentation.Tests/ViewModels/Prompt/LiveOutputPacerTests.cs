using Paarde.Presentation.ViewModels.Prompt;

namespace Paarde.Presentation.Tests.ViewModels.Prompt;

public sealed class LiveOutputPacerTests
{
    private readonly LiveOutputPacer _sut = new();

    [Fact]
    public void TheFirstChunk_IsPushedStraightAway_AndTheNextWaitsForTheTimer()
    {
        Assert.True(_sut.Add("a"));
        Assert.Equal("a", _sut.TakeForPush());
        Assert.False(_sut.HasUnpushed);

        Assert.False(_sut.Add("b"));
        Assert.True(_sut.HasUnpushed);
        Assert.Equal("ab", _sut.TakeForPush());
    }

    [Fact]
    public void APushBeforeAnyText_HasNoRawOutput()
    {
        Assert.Null(_sut.TakeForPush());
    }

    [Fact]
    public void Reset_StartsANewRun()
    {
        _sut.Add("old");
        _sut.TakeForPush();
        _sut.Reset();

        Assert.False(_sut.HasUnpushed);
        Assert.True(_sut.Add("new"));
        Assert.Equal("new", _sut.TakeForPush());
    }
}
