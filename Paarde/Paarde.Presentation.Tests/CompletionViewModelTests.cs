using Paarde.Presentation.Models;
using Paarde.Presentation.ViewModels;

namespace Paarde.Presentation.Tests;

// specs/codemode-autocomplete T3, T4, T5, T6 and T9.
public class CompletionViewModelTests
{
    private static readonly CompletionItem[] ThreeItems =
    [
        new("Bar", "Bar", CompletionItemKind.Word),
        new("Baz", "Baz", CompletionItemKind.Word),
        new("Qux", "Qux", CompletionItemKind.Word),
    ];

    [Fact]
    public void OpenWithThreeItemsShowsThemAndSelectsTheFirst()
    {
        var vm = new CompletionViewModel();

        vm.OpenCommand.Execute(ThreeItems);

        Assert.True(vm.IsOpen);
        Assert.Equal(ThreeItems, vm.Items);
        Assert.Equal(0, vm.SelectedIndex);
        Assert.Same(ThreeItems[0], vm.SelectedItem);
    }

    [Fact]
    public void OpenWithNoItemsStaysClosed()
    {
        var vm = new CompletionViewModel();

        vm.OpenCommand.Execute(Array.Empty<CompletionItem>());

        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Items);
        Assert.Equal(-1, vm.SelectedIndex);
        Assert.Null(vm.SelectedItem);
    }

    [Fact]
    public void CancelClosesThePopupAndClearsTheSelection()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);

        vm.CancelCommand.Execute(null);

        // The view model holds no document, so closing it can't change the document.
        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Items);
        Assert.Null(vm.SelectedItem);
    }

    [Fact]
    public void CommitReplacesThePartialWordWithTheSelectedItem()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        const string text = "foo.Ba";

        var edit = vm.Commit(text, text.Length);

        Assert.NotNull(edit);
        Assert.Equal("foo.Bar", edit.ApplyTo(text));
        Assert.Equal("foo.Bar".Length, edit.CaretOffset);
        Assert.False(vm.IsOpen);
    }

    [Fact]
    public void CommitInsertsTheItemMovedTo()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.MoveDownCommand.Execute(null);
        const string text = "foo.Ba";

        var edit = vm.Commit(text, text.Length);

        Assert.NotNull(edit);
        Assert.Equal("foo.Baz", edit.ApplyTo(text));
    }

    [Fact]
    public void CommitLeavesTextAfterTheCaretAlone()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        const string text = "foo.Ba);";

        var edit = vm.Commit(text, "foo.Ba".Length);

        Assert.NotNull(edit);
        Assert.Equal("foo.Bar);", edit.ApplyTo(text));
        Assert.Equal("foo.Bar".Length, edit.CaretOffset);
    }

    [Fact]
    public void CommitRightAfterTheDotInserts()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        const string text = "foo.";

        var edit = vm.Commit(text, text.Length);

        Assert.NotNull(edit);
        Assert.Equal(0, edit.Length);
        Assert.Equal("foo.Bar", edit.ApplyTo(text));
    }

    [Fact]
    public void CommitWithThePopupClosedReturnsNothing()
    {
        var vm = new CompletionViewModel();

        var edit = vm.Commit("foo.Ba", 6);

        Assert.Null(edit);
        Assert.False(vm.IsOpen);
    }

    [Fact]
    public void ReopeningWithNewItemsAnnouncesTheNewSelectedItem()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        CompletionItem[] other = [new("Count", "Count", CompletionItemKind.Property)];

        vm.OpenCommand.Execute(other);

        Assert.Equal(0, vm.SelectedIndex);
        Assert.Same(other[0], vm.SelectedItem);
        Assert.Contains(nameof(CompletionViewModel.SelectedItem), changed);
    }

    [Fact]
    public void MoveUpOnTheFirstItemStaysThere()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);

        vm.MoveUpCommand.Execute(null);

        Assert.Equal(0, vm.SelectedIndex);
        Assert.Same(ThreeItems[0], vm.SelectedItem);
    }

    [Fact]
    public void MoveDownOnTheLastItemStaysThere()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.MoveDownCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);

        vm.MoveDownCommand.Execute(null);

        Assert.Equal(2, vm.SelectedIndex);
        Assert.Same(ThreeItems[2], vm.SelectedItem);
    }

    [Fact]
    public void MoveDownTwiceFromTheFirstItemSelectsTheThird()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);

        vm.MoveDownCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);

        Assert.Equal(2, vm.SelectedIndex);
        Assert.Same(ThreeItems[2], vm.SelectedItem);
    }

    [Fact]
    public void TypingALetterKeepsOnlyItemsStartingWithIt()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        const string text = "foo.b";

        vm.Filter(text, text.Length);

        Assert.True(vm.IsOpen);
        Assert.Equal(new[] { ThreeItems[0], ThreeItems[1] }, vm.Items);
        Assert.Equal(0, vm.SelectedIndex);
    }

    [Fact]
    public void FilterIgnoresCase()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        const string text = "foo.QU";

        vm.Filter(text, text.Length);

        Assert.Equal(new[] { ThreeItems[2] }, vm.Items);
    }

    [Fact]
    public void TypingSomethingNothingStartsWithClosesThePopup()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.Filter("foo.b", 5);

        vm.Filter("foo.bz", 6);

        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Items);
        Assert.Null(vm.SelectedItem);
    }

    [Fact]
    public void DeletingTheDotClosesThePopup()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);

        vm.Filter("foo", 3);

        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Items);
    }

    [Fact]
    public void BackspacingALetterWidensTheListAgain()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.Filter("foo.q", 5);

        vm.Filter("foo.", 4);

        Assert.True(vm.IsOpen);
        Assert.Equal(ThreeItems, vm.Items);
    }

    [Fact]
    public void FilterResetsTheSelectionToTheFirstMatch()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.MoveDownCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);

        vm.Filter("foo.b", 5);

        Assert.Equal(0, vm.SelectedIndex);
        Assert.Same(ThreeItems[0], vm.SelectedItem);
    }

    [Fact]
    public void FilterWithThePopupClosedDoesNothing()
    {
        var vm = new CompletionViewModel();

        vm.Filter("foo.b", 5);

        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Items);
    }

    [Fact]
    public void SelectPicksTheClickedItem()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);

        vm.SelectCommand.Execute(2);

        Assert.Equal(2, vm.SelectedIndex);
        Assert.Same(ThreeItems[2], vm.SelectedItem);
    }

    [Fact]
    public void CommittingAClickedItemInsertsIt()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.SelectCommand.Execute(2);
        const string text = "foo.";

        var edit = vm.Commit(text, text.Length);

        Assert.NotNull(edit);
        Assert.Equal("foo.Qux", edit.ApplyTo(text));
        Assert.False(vm.IsOpen);
    }

    [Fact]
    public void SelectOutsideTheListKeepsTheSelection()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(ThreeItems);
        vm.MoveDownCommand.Execute(null);

        vm.SelectCommand.Execute(3);
        vm.SelectCommand.Execute(-1);

        Assert.Equal(1, vm.SelectedIndex);
    }

    [Fact]
    public void SelectWithThePopupClosedDoesNothing()
    {
        var vm = new CompletionViewModel();

        vm.SelectCommand.Execute(0);

        Assert.False(vm.IsOpen);
        Assert.Equal(-1, vm.SelectedIndex);
    }

    [Fact]
    public void MovingWithNoItemsLeavesNothingSelected()
    {
        var vm = new CompletionViewModel();
        vm.OpenCommand.Execute(Array.Empty<CompletionItem>());

        vm.MoveDownCommand.Execute(null);
        vm.MoveUpCommand.Execute(null);

        Assert.Equal(-1, vm.SelectedIndex);
        Assert.Null(vm.SelectedItem);
    }
}
