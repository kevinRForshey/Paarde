using Paarde.Core.SpecImport;
using Xunit;

namespace Paarde.Core.Tests.SpecImport;

// T2.1: SpecImportAddress validation (R1.3, R1.4, AC-4).
public class SpecImportAddressTests
{
    private const string InvalidMessage =
        "That isn't a valid web address. Use a full address starting with http:// or https://.";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n ")]
    public void Empty_or_whitespace_input_is_rejected_with_a_message(string? input)
    {
        var ok = SpecImportAddress.TryParse(input, out var url, out var error);

        Assert.False(ok);
        Assert.Null(url);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("ftp://example.com/specs/payment-retries")]
    [InlineData("file:///home/user/specs/requirements.md")]
    [InlineData("file:///C:/specs/requirements.md")]
    [InlineData("example.com")]
    [InlineData("example.com/wiki/spec")]
    [InlineData("http://")]
    [InlineData("https://")]
    public void Non_http_or_malformed_addresses_are_rejected_as_invalid(string input)
    {
        var ok = SpecImportAddress.TryParse(input, out var url, out var error);

        Assert.False(ok);
        Assert.Null(url);
        Assert.Equal(InvalidMessage, error);
        Assert.Equal(SpecImportAddress.InvalidAddressMessage, error);
    }

    [Theory]
    [InlineData("http://localhost:8080/specs/page", "http", "localhost", 8080)]
    [InlineData("https://wiki.example.com:8443/display/ENG/Payment+retries", "https", "wiki.example.com", 8443)]
    [InlineData("http://example.com/spec", "http", "example.com", 80)]
    [InlineData("  https://example.com/spec  ", "https", "example.com", 443)]
    public void Http_and_https_addresses_are_accepted(string input, string scheme, string host, int port)
    {
        var ok = SpecImportAddress.TryParse(input, out var url, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.NotNull(url);
        Assert.True(url!.IsAbsoluteUri);
        Assert.Equal(scheme, url.Scheme);
        Assert.Equal(host, url.Host);
        Assert.Equal(port, url.Port);
    }

    [Fact]
    public void An_idn_host_is_accepted()
    {
        var ok = SpecImportAddress.TryParse("https://bücher.example/specs/zahlung", out var url, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.NotNull(url);
        Assert.Equal("https", url!.Scheme);
        Assert.Equal("xn--bcher-kva.example", url.IdnHost);
    }
}
