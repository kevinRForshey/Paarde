using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// specs/codemode-autocomplete T3: the state behind Code mode's "." autocomplete popup. It keeps no
// reference to the editor or the document text, so it stays UI-agnostic and can't change the
// document by itself; the editor view (T7) applies whatever Commit hands back (T5). One instance per
// editor: it is registered as transient in AddPaardePresentation(), so each view that asks gets its own.
// The provider comes in through the constructor so the view never looks it up itself
// (ViewServiceLookupTests: views reach services through their view model).
public partial class CompletionViewModel : ObservableObject
{
    private readonly ICompletionProvider provider;

    // For tests and hosts without autocomplete: Open still works, Suggest finds nothing.
    public CompletionViewModel()
        : this(new EmptyCompletionProvider())
    {
    }

    public CompletionViewModel(ICompletionProvider provider)
    {
        this.provider = provider;
    }

    // The suggestions the popup lists. An ObservableCollection so a bound ListBox follows Clear/Add
    // without the view having to rebuild itself.
    public ObservableCollection<CompletionItem> Items { get; } = new();

    // T6: every suggestion Open was given. Items is the filtered view of it, so backspacing over a
    // typed letter can bring entries back.
    private readonly List<CompletionItem> allItems = new();

    [ObservableProperty]
    private bool isOpen;

    // -1 means nothing is selected (the popup is closed or the list is empty).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedItem))]
    private int selectedIndex = -1;

    // Derived from SelectedIndex rather than stored, so the two can never disagree.
    public CompletionItem? SelectedItem =>
        SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : null;

    // Shows the popup with these suggestions and selects the first. An empty or missing list leaves
    // the popup closed: there is nothing to pick from.
    [RelayCommand]
    private void Open(IReadOnlyList<CompletionItem>? items)
    {
        allItems.Clear();
        allItems.AddRange(items ?? Array.Empty<CompletionItem>());
        ShowItems(allItems);
    }

    // T7: called by the editor right after a "." is typed, with the caret just past it. Asks the
    // provider for suggestions and opens the popup with them (it stays closed when there are none).
    public void Suggest(string documentText, int caretOffset) =>
        Open(provider.GetCompletions(documentText, caretOffset));

    // T6: narrows the list to what has been typed since the ".". Like Commit, the view model holds no
    // document, so the editor calls this with its text and caret after each change while the popup is
    // open. It always filters the full list from Open, so deleting a letter widens the list again.
    // The popup closes when the character before the typed word is no longer a "." (backspaced past
    // it), or when nothing starts with the typed text. Matching ignores case and uses InsertText,
    // since that is the text the typed letters are the start of.
    public void Filter(string documentText, int caretOffset)
    {
        if (!IsOpen)
        {
            return;
        }

        var caret = Math.Clamp(caretOffset, 0, documentText.Length);
        var start = PartialWordStart(documentText, caret);
        if (start == 0 || documentText[start - 1] != '.')
        {
            Close();
            return;
        }

        var typed = documentText.Substring(start, caret - start);
        var matches = allItems
            .Where(item => item.InsertText.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0)
        {
            Close();
            return;
        }

        ShowItems(matches);
    }

    // T4: Up and Down move the selection one item at a time and stop at the first and last item
    // instead of wrapping around. With the popup closed or the list empty there is nothing to move
    // through, so the keys do nothing, which keeps SelectedIndex at -1.
    [RelayCommand]
    private void MoveUp()
    {
        if (!IsOpen || Items.Count == 0)
        {
            return;
        }

        SelectedIndex = Math.Max(SelectedIndex - 1, 0);
    }

    [RelayCommand]
    private void MoveDown()
    {
        if (!IsOpen || Items.Count == 0)
        {
            return;
        }

        SelectedIndex = Math.Min(SelectedIndex + 1, Items.Count - 1);
    }

    // T5: inserts the selected item. The view model holds no document, so the editor passes in its text
    // and caret and gets back the edit to apply: the partly typed word after the "." (from its start
    // to the caret) replaced with the item's InsertText. Returns null, after closing, when the popup
    // isn't open or nothing is selected. A plain method rather than a [RelayCommand] because a
    // generated command can't return the edit.
    public CompletionTextEdit? Commit(string documentText, int caretOffset)
    {
        // Read the selection before Close() clears the list.
        var item = IsOpen ? SelectedItem : null;
        Close();
        if (item is null)
        {
            return null;
        }

        var caret = Math.Clamp(caretOffset, 0, documentText.Length);
        var start = PartialWordStart(documentText, caret);

        return new CompletionTextEdit(start, caret - start, item.InsertText);
    }

    // Closes the popup without inserting anything.
    [RelayCommand]
    private void Cancel() => Close();

    // T9: a click on an item selects it; the view then calls Commit for a double click. An index
    // outside the list, or a click while the popup is closed, is ignored, so a late click can't
    // leave SelectedIndex pointing at nothing.
    [RelayCommand]
    private void Select(int index)
    {
        if (!IsOpen || index < 0 || index >= Items.Count)
        {
            return;
        }

        SelectedIndex = index;
    }

    // Same rule as DocumentMemberCompletionProvider, so Commit replaces the same partial word the
    // provider stepped over to find the ".".
    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    // Where the identifier just before the caret starts; the caret itself when it sits right after
    // the ".". Shared by Commit (the range to replace) and Filter (the text to match).
    private static int PartialWordStart(string documentText, int caret)
    {
        var start = caret;
        while (start > 0 && IsIdentifierPart(documentText[start - 1]))
        {
            start--;
        }

        return start;
    }

    // Replaces what the popup lists, selects the first entry and opens the popup if there is anything
    // to pick. Filtering resets the selection to the first match, like reopening does.
    private void ShowItems(IEnumerable<CompletionItem> items)
    {
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        SelectedIndex = Items.Count > 0 ? 0 : -1;
        // Reopening or refiltering can leave SelectedIndex at 0, which raises no change for it, yet
        // the item at index 0 may now be a different one, so tell bindings about SelectedItem directly.
        OnPropertyChanged(nameof(SelectedItem));
        IsOpen = Items.Count > 0;
    }

    private void Close()
    {
        IsOpen = false;
        allItems.Clear();
        Items.Clear();
        SelectedIndex = -1;
        OnPropertyChanged(nameof(SelectedItem));
    }
}
