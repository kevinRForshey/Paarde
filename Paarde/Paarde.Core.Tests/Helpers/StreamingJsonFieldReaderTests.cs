using Paarde.Core.Helpers;

namespace Paarde.Core.Tests.Helpers;

public class StreamingJsonFieldReaderTests
{
    [Theory]
    [InlineData("{\"tutorial\": \"Hi", 14)]
    [InlineData("{ \"tutorial\" :\n \"Hi", 17)]
    [InlineData("{\"files\":[],\"answer\":\"Hi", 22)]
    public void FindStringValueStart_FindsAnyKey(string text, int expected)
    {
        Assert.Equal(expected, StreamingJsonFieldReader.FindStringValueStart(text, 0, "tutorial", "answer"));
    }

    [Theory]
    [InlineData("{\"tutor")]
    [InlineData("{\"tutorial\"")]
    [InlineData("{\"tutorial\": ")]
    [InlineData("{\"tutorial\": 42")]
    [InlineData("{\"tutorialX\": \"no\"")]
    [InlineData("")]
    public void FindStringValueStart_NotThereYet(string text)
    {
        Assert.Equal(-1, StreamingJsonFieldReader.FindStringValueStart(text, 0, "tutorial"));
    }

    [Fact]
    public void FindStringValueStart_SearchesFromTheStartIndex()
    {
        const string text = "{\"a\":\"x\",\"a\":\"y\"}";

        Assert.Equal(6, StreamingJsonFieldReader.FindStringValueStart(text, -5, "a"));
        Assert.Equal(14, StreamingJsonFieldReader.FindStringValueStart(text, 8, "a"));
    }

    [Theory]
    [InlineData("plain\" rest", "plain")]
    [InlineData("still coming", "still coming")]
    [InlineData(@"a\nb\tc\rd\be\ff", "a\nb\tc\rd\be\ff")]
    [InlineData(@"q\""q\\s\/", "q\"q\\s/")]
    [InlineData(@"Aé!", "Aé!")]
    [InlineData(@"\uZZZZok", "ok")]
    [InlineData(@"cut \", "cut ")]
    [InlineData(@"cut \u00", "cut ")]
    [InlineData(@"odd \x", "odd x")]
    public void DecodePartialString(string value, string expected)
    {
        Assert.Equal(expected, StreamingJsonFieldReader.DecodePartialString("\"" + value, 1));
    }
}
