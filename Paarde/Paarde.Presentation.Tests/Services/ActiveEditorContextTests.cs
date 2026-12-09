using Paarde.Core.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.Tests.Services;

public sealed class ActiveEditorContextTests
{
    private readonly ActiveEditorContext _sut = new();
    private readonly object _first = new();
    private readonly object _second = new();

    [Fact]
    public void Navigation_ReachesOnlyTheLatestOwner()
    {
        var jumps = new List<string>();
        _sut.RequestNavigation(new LspPosition(0, 0));

        _sut.Claim(_first, _ => jumps.Add("first"));
        _sut.Claim(_second, _ => jumps.Add("second"));
        _sut.RequestNavigation(new LspPosition(1, 0));

        Assert.Equal(["second"], jumps);
        Assert.True(_sut.IsOwnedBy(_second));
        Assert.False(_sut.IsOwnedBy(_first));
    }

    [Fact]
    public void Release_ByAFormerOwner_LeavesTheNewOneInPlace()
    {
        var cleared = false;
        _sut.Changed += position => cleared |= position is null;
        _sut.Claim(_first, _ => { });
        _sut.Claim(_second, _ => { });

        _sut.Release(_first);

        Assert.True(_sut.IsOwnedBy(_second));
        Assert.False(cleared);
    }

    [Fact]
    public void Release_ByTheOwner_ClearsTheCaretAndDocument()
    {
        LspPosition? caret = new(3, 4);
        var document = "a.cs";
        _sut.Changed += position => caret = position;
        _sut.DocumentChanged += (path, _) => document = path;
        var jumped = false;
        _sut.Claim(_first, _ => jumped = true);

        _sut.Release(_first);
        _sut.RequestNavigation(new LspPosition(0, 0));

        Assert.Null(caret);
        Assert.Null(document);
        Assert.False(jumped);
        Assert.False(_sut.IsOwnedBy(_first));
    }
}
