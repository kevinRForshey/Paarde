using Paarde.Presentation.Helpers;

namespace Paarde.Presentation.Tests.Helpers;

public class SettingsSearchTests
{
    private const string AnthropicApi = "Anthropic API · API key · Model";

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void EmptyQueryMatchesEverything(string? query)
    {
        Assert.True(SettingsSearch.Matches(AnthropicApi, query));
    }

    [Theory]
    [InlineData("api")]
    [InlineData("API KEY")]
    [InlineData("  key   model ")]
    public void EveryWordMustAppearIgnoringCase(string query)
    {
        Assert.True(SettingsSearch.Matches(AnthropicApi, query));
    }

    [Fact]
    public void AWordThatIsMissingFails()
    {
        Assert.False(SettingsSearch.Matches(AnthropicApi, "api proxy"));
    }

    [Fact]
    public void NoKeywordsOnlyMatchAnEmptyQuery()
    {
        Assert.False(SettingsSearch.Matches(null, "theme"));
        Assert.True(SettingsSearch.Matches(string.Empty, ""));
    }
}
