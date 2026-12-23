using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests;

// specs/codemode-autocomplete T2.
public class DocumentMemberCompletionProviderTests
{
    private readonly DocumentMemberCompletionProvider _provider = new();

    // The caret goes where "|" is; the marker itself is removed from the text.
    private IReadOnlyList<CompletionItem> Complete(string textWithCaret)
    {
        var caret = textWithCaret.IndexOf('|');
        return _provider.GetCompletions(textWithCaret.Remove(caret, 1), caret);
    }

    private static string[] Names(IReadOnlyList<CompletionItem> items) => items.Select(i => i.InsertText).ToArray();

    [Fact]
    public void SuggestsMembersUsedOnTheSameIdentifierElsewhere()
    {
        var items = Complete("foo.Bar(); foo.Baz = 1; foo.|");

        Assert.Equal(new[] { "Bar", "Baz" }, Names(items));
        Assert.All(items, i => Assert.Equal(i.InsertText, i.DisplayText));
        Assert.All(items, i => Assert.Equal(CompletionItemKind.Word, i.Kind));
    }

    [Theory]
    [InlineData("foo.Bar; var x = 1.|")]
    [InlineData("foo.Bar; var x = 1.5|")]
    public void DotInsideANumberGivesNothing(string textWithCaret)
    {
        Assert.Empty(Complete(textWithCaret));
    }

    [Theory]
    [InlineData("foo.|")]
    [InlineData("bar.Baz; foo.|")]
    [InlineData("foo.Bar; foo|")]
    [InlineData("foo.Bar; .|")]
    [InlineData("|foo.Bar")]
    public void NothingMatchingGivesAnEmptyList(string textWithCaret)
    {
        Assert.Empty(Complete(textWithCaret));
    }

    [Fact]
    public void IgnoresIdentifiersThatOnlyEndWithTheTarget()
    {
        Assert.Equal(new[] { "Bar" }, Names(Complete("myfoo.Qux; foo.Bar; foo.|")));
    }

    [Fact]
    public void PartlyTypedMemberDoesNotSuggestItself()
    {
        Assert.Equal(new[] { "Bar", "Baz" }, Names(Complete("foo.Bar; foo.Baz; foo.Ba|")));
    }

    [Fact]
    public void ListsEachMemberOnce()
    {
        Assert.Equal(new[] { "Bar" }, Names(Complete("foo.Bar; foo.Bar(); foo.|")));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(99)]
    public void CaretOutsideTheTextGivesNothing(int caretOffset)
    {
        Assert.Empty(_provider.GetCompletions("foo.Bar; foo.", caretOffset));
    }
}
