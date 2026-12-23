using System.IO;
using System.Linq;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Microsoft.Extensions.Logging;

using Paarde.Avalonia.Controls;
using Paarde.Avalonia.Helpers;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;
using Paarde.Presentation.ViewModels.Workbench;

namespace Paarde.Avalonia.Views;

public partial class ExplorerFileTabControl : UserControl
{
    // Display wrapper for ReferencesListBox - pure formatting (file name + line
    // number), so it lives here rather than on OpenFileTabViewModel or LspLocation itself.
    private sealed record ReferenceListItem(string DisplayText, LspLocation Location)
    {
        public override string ToString() => DisplayText;
    }

    // One ExplorerFileTabControl instance per open tab, but DataContext is still assigned by the TabControl.ContentTemplate
    // after this constructor runs - tracked here so ScrollToHunkRequested can be unsubscribed if
    // DataContext is ever reassigned, same caution TutorialDetailControl takes with its own owner
    // reference even though it's likewise expected to be set once.
    private OpenFileTabViewModel? _viewModel;

    // Same ResizablePaneHelper convention ExplorerView.axaml.cs's
    // own _paneHelper already uses for its tree pane, persisted per this control rather than
    // per-page since every open tab gets its own OutlinePanelGrid.
    // Where UiTask.Run reports async work that failed unexpectedly.
    private readonly ILogger _logger = App.GetService<ILogger<ExplorerFileTabControl>>();

    private readonly ResizablePaneHelper _outlinePaneHelper;

    private readonly IActiveEditorContext _activeEditorContext;

    // specs/tool-window-shell T21: the open files this tab is one of. Go to Definition, Find
    // References and the outline jump through it, wherever the tab is shown (a centre tab in the
    // shell, or WinUI's Explorer page).
    private readonly OpenFilesViewModel _files = App.GetService<OpenFilesViewModel>();

    // specs/codemode-autocomplete T7: the "." popup's state belongs to this editor alone. The view model
    // is transient, so each tab gets its own, and it holds the shared provider itself.
    private readonly CompletionViewModel _completion = App.GetService<CompletionViewModel>();

    public ExplorerFileTabControl()
    {
        InitializeComponent();

        _activeEditorContext = App.GetService<IActiveEditorContext>();

        _outlinePaneHelper = new ResizablePaneHelper(OutlinePanelGrid.ColumnDefinitions[0], App.GetService<ILocalSettingsService>(), WorkspaceLayoutSettingsKeys.OutlinePanelWidth, defaultWidth: 200);
        Loaded += (_, _) => UiTask.Run(_logger, () => _outlinePaneHelper.RestoreAsync(), "ExplorerFileTabControl.Loaded");
        OutlineSplitter.DragCompleted += (_, _) => _outlinePaneHelper.OnSplitterDragCompleted();

        // A cross-file jump opens or activates a different tab, which gets a brand-new
        // ExplorerFileTabControl instance (ExplorerView.axaml's TabControl.ContentTemplate) - same
        // "apply once this control is attached to the visual tree" shape
        // TutorialDetailControl.ApplyPendingStepTarget already needs for its own cross-file jumps.
        Loaded += (_, _) => ApplyPendingCaretTarget();

        // T21: a jump to a file whose tab is already open (but hidden behind another tab) changes
        // no text, so the caret is applied when the tab becomes the selected file instead.
        Loaded += (_, _) => _files.PropertyChanged += OnFilesPropertyChanged;
        Unloaded += (_, _) => _files.PropertyChanged -= OnFilesPropertyChanged;

        // Mirrors TutorialDetailControl.ApplyPendingStepTarget's
        // jump-to-target feature, adapted from an ItemsControl row index (DiffsDetailControl's
        // ScrollToHunk) to CodeEditor's own caret API, since this editor shows the file as running
        // text rather than a row-per-DiffLine list.
        DataContextChanged += OnDataContextChanged;

        // T13.1.3/T13.2.2 (same handler shape as TutorialDetailControl.OnDiffHunkActionRequested):
        // the gutter's Accept/Reject buttons forward into PendingChange's own hunk selection -
        // there's nothing to do on a plain tab with no PendingChange.
        Editor.DiffHunkActionRequested += OnDiffHunkActionRequested;

        // Editor itself has no ILlmRunner - this control's DataContext
        // (OpenFileTabViewModel) owns the ghost-text/completion round trip directly now, since
        // both only ever need this one file's own state.
        Editor.GhostTextRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is OpenFileTabViewModel tab)
            {
                await tab.RequestGhostTextCompletionAsync(e.TextBeforeCaret, e.TextAfterCaret);
            }
        }, "ExplorerFileTabControl.GhostTextRequested");

        // A cross-file jump only reflects into Editor.Text once Content's
        // binding runs, so TextChanged is the reliable place to apply a pending caret target -
        // same "react to TextChanged" pattern TutorialDetailControl already established for its
        // own pending-step-target pull. The direct call right after each await below covers the
        // same-file case, where Editor.Text never changes and TextChanged never fires.
        Editor.TextChanged += (_, _) => ApplyPendingCaretTarget();

        // GoToDefinition/FindReferences go through the open files, since a cross-file jump opens or
        // selects a different tab.
        Editor.GoToDefinitionRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is not OpenFileTabViewModel tab)
            {
                return;
            }

            await _files.GoToDefinitionAsync(tab.FilePath, e.Position);
            ApplyPendingCaretTarget();
        }, "ExplorerFileTabControl.GoToDefinitionRequested");

        Editor.FindReferencesRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is not OpenFileTabViewModel tab)
            {
                return;
            }

            var locations = await _files.FindReferencesAsync(tab.FilePath, e.Position);
            ShowReferencesFlyout(locations);
        }, "ExplorerFileTabControl.FindReferencesRequested");

        // Same "Editor just reports, ViewModel decides" split as
        // GhostTextRequested above - the round trip here hits the language server directly rather
        // than ILlmRunner. CompletionItems is bound in XAML now, so there's nothing to assign back
        // imperatively once the request completes.
        Editor.CompletionRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is OpenFileTabViewModel tab)
            {
                await tab.RequestCompletionAsync(e.Position);
            }
        }, "ExplorerFileTabControl.CompletionRequested");

        // Same "Editor just reports, ViewModel decides" split as
        // GhostTextRequested/CompletionRequested above - DocumentSymbols is bound in XAML, so there's
        // nothing to assign back imperatively once the request completes.
        Editor.DocumentSymbolsRequested += (_, _) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is OpenFileTabViewModel tab)
            {
                await tab.RequestDocumentSymbolsAsync();
            }
        }, "ExplorerFileTabControl.DocumentSymbolsRequested");

        // Same "Editor just reports, ViewModel decides" split as
        // CompletionRequested above - HoverSuggestion is bound in XAML, so there's nothing to
        // assign back imperatively once the request completes.
        Editor.HoverRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is OpenFileTabViewModel tab)
            {
                await tab.RequestHoverAsync(e.Position);
            }
        }, "ExplorerFileTabControl.HoverRequested");

        // The editor that last had focus owns IActiveEditorContext (the status bar's caret readout,
        // Go to Symbol's outline and jump). Losing focus only clears the caret readout: opening Go
        // to Symbol from inside the editor moves focus to the picker before the pick is made, so
        // the outline and jump have to stay.
        // AvaloniaEdit's TextEditor never holds focus itself - it passes it to its inner TextArea
        // and marks GotFocus handled, so Editor.IsFocused stays false and Editor.GotFocus never
        // fires - which is why focus is tracked on the TextArea.
        var textArea = Editor.TextArea;
        Editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == CodeEditor.CaretPositionProperty && textArea.IsFocused && _activeEditorContext.IsOwnedBy(this))
            {
                _activeEditorContext.SetCaretPosition(Editor.CaretPosition);
            }

            // DocumentSymbols is re-reported on every settled-edit refresh (T3's debounce) so the
            // symbol picker never filters against a stale outline.
            if (e.Property == CodeEditor.DocumentSymbolsProperty && _activeEditorContext.IsOwnedBy(this) && DataContext is OpenFileTabViewModel tab)
            {
                _activeEditorContext.SetActiveDocument(tab.FilePath, Editor.DocumentSymbols);
            }
        };
        textArea.GotFocus += (_, _) => TakeActiveEditor();

        // specs/code-mode T12 (R5.2): the selection goes to the Code session's prompt as a chip.
        textArea.SelectionChanged += (_, _) =>
        {
            if (_activeEditorContext.IsOwnedBy(this))
            {
                _activeEditorContext.SetSelection(CurrentSelection());
            }
        };
        textArea.LostFocus += (_, _) =>
        {
            if (_activeEditorContext.IsOwnedBy(this))
            {
                _activeEditorContext.SetCaretPosition(null);
            }
        };

        // specs/codemode-autocomplete T7: typing "." asks the provider and opens the popup at the caret;
        // every later edit refilters it (T6's Filter is a no-op while the popup is closed).
        CompletionPopup.DataContext = _completion;
        CompletionPopup.PlacementTarget = textArea.TextView;
        textArea.TextEntered += OnTextAreaTextEnteredForCompletion;

        // specs/codemode-autocomplete T8: Tunnel on the CodeEditor runs before the TextArea's own tunnel
        // handler (ghost-text Tab/Escape) and before AvaloniaEdit's Enter/Tab/arrow bindings, so while the
        // popup is open those keys drive the popup and never reach the editor.
        Editor.AddHandler(KeyDownEvent, OnEditorKeyDownForCompletion, RoutingStrategies.Tunnel);

        // specs/codemode-autocomplete T9: mouse picks and a click outside the popup closes it.
        CompletionListBox.AddHandler(PointerPressedEvent, OnCompletionListPointerPressed, RoutingStrategies.Tunnel);
        CompletionPopup.Closed += OnCompletionPopupClosed;
        Editor.TextChanged += (_, _) =>
        {
            if (Editor.Document is { } document)
            {
                _completion.Filter(document.Text, Editor.CaretOffset);
            }
        };
        Unloaded += (_, _) => _completion.CancelCommand.Execute(null);

        // A closed tab's control leaves the visual tree; it mustn't keep owning the context.
        Unloaded += (_, _) => ReleaseActiveEditor();
    }

    // Go to Symbol only ever jumps within the file that's already
    // focused (SymbolQuickPickViewModel filters that same tab's own DocumentSymbols), so this
    // moves the caret directly rather than going through ExplorerViewModel's cross-file
    // NavigateToLocation/TakePendingCaretTarget path T4-T6 use for jumps that can open another tab.
    private void JumpCaretTo(LspPosition position)
    {
        if (Editor.Document is null)
        {
            return;
        }

        try
        {
            var offset = Editor.Document.GetOffset(position.Line + 1, position.Character + 1);
            Editor.CaretOffset = Math.Clamp(offset, 0, Editor.Document.TextLength);
            Editor.TextArea.Caret.BringCaretToView();
        }
        catch (ArgumentOutOfRangeException)
        {
            // Stale position from a file that's since changed since the picker's list was built -
            // nothing sensible to do but skip it.
        }
    }

    private void TakeActiveEditor()
    {
        _activeEditorContext.Claim(this, JumpCaretTo);
        _activeEditorContext.SetCaretPosition(Editor.CaretPosition);
        _activeEditorContext.SetActiveDocument((DataContext as OpenFileTabViewModel)?.FilePath, Editor.DocumentSymbols);
        _activeEditorContext.SetSelection(CurrentSelection());
    }

    private EditorSelection? CurrentSelection()
    {
        if (Editor.Document is not { } document || Editor.SelectionLength == 0)
        {
            return null;
        }

        var start = document.GetLineByOffset(Editor.SelectionStart).LineNumber;
        var end = document.GetLineByOffset(Editor.SelectionStart + Editor.SelectionLength).LineNumber;
        return new EditorSelection(start, end, Editor.SelectedText);
    }

    private void ReleaseActiveEditor() => _activeEditorContext.Release(this);

    // specs/codemode-autocomplete T7: the caret already sits just past the "." when TextEntered fires,
    // which is the offset CompletionViewModel.Suggest (and its provider) expects.
    private void OnTextAreaTextEnteredForCompletion(object? sender, TextInputEventArgs e)
    {
        if (e.Text != "." || Editor.IsReadOnly || Editor.Document is not { } document)
        {
            return;
        }

        // An already-open popup doesn't move when its anchor changes, so close it first.
        _completion.CancelCommand.Execute(null);
        PlaceCompletionPopupAtCaret();
        _completion.Suggest(document.Text, Editor.CaretOffset);
    }

    // The caret rectangle is in document coordinates; taking off the scroll offset gives its place in
    // the TextView (the popup's PlacementTarget), so the popup opens right under the ".".
    private void PlaceCompletionPopupAtCaret()
    {
        var textView = Editor.TextArea.TextView;
        var caret = Editor.TextArea.Caret.CalculateCaretRectangle();
        CompletionPopup.PlacementRect = caret.Translate(-textView.ScrollOffset);
    }

    // specs/codemode-autocomplete T8: while the popup is open, Up/Down move the selection, Enter/Tab insert
    // the selected item and Escape closes it. Each is marked handled so the editor gets no newline, tab
    // character or caret move. Keys with modifiers, and every key while the popup is closed, pass through.
    private void OnEditorKeyDownForCompletion(object? sender, KeyEventArgs e)
    {
        if (!_completion.IsOpen || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Up:
                _completion.MoveUpCommand.Execute(null);
                break;
            case Key.Down:
                _completion.MoveDownCommand.Execute(null);
                break;
            case Key.Enter:
            case Key.Tab:
                CommitCompletion();
                break;
            case Key.Escape:
                _completion.CancelCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    // specs/codemode-autocomplete T9: one click selects the item under the pointer and a double click
    // inserts it, the same convention as AvaloniaEdit's own CompletionWindow. The handler runs on the
    // tunnel and marks the click handled, so the ListBox never selects or takes focus itself: the
    // selection stays the view model's (SelectedIndex is bound OneWay) and the caret stays in the editor.
    // Hover isn't handled, so moving over the list changes nothing. Clicks that miss a row (the
    // scrollbar) pass through.
    private void OnCompletionListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(CompletionListBox).Properties.IsLeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } container)
        {
            return;
        }

        e.Handled = true;
        _completion.SelectCommand.Execute(CompletionListBox.IndexFromContainer(container));
        if (e.ClickCount >= 2)
        {
            CommitCompletion();
        }
    }

    // Light dismiss (a click outside) closes only the Popup control; the view model is still open then,
    // so cancel it. When the view model closed the popup itself, IsOpen is already false.
    private void OnCompletionPopupClosed(object? sender, EventArgs e)
    {
        if (_completion.IsOpen)
        {
            _completion.CancelCommand.Execute(null);
        }
    }

    // Commit closes the popup before this edits the document, so the TextChanged refilter it causes
    // does nothing.
    private void CommitCompletion()
    {
        if (Editor.Document is not { } document)
        {
            _completion.CancelCommand.Execute(null);
            return;
        }

        if (_completion.Commit(document.Text, Editor.CaretOffset) is not { } edit)
        {
            return;
        }

        document.Replace(edit.Start, edit.Length, edit.NewText);
        Editor.CaretOffset = Math.Clamp(edit.CaretOffset, 0, document.TextLength);
    }

    private void ShowReferencesFlyout(IReadOnlyList<LspLocation> locations)
    {
        if (locations.Count == 0)
        {
            return;
        }

        ReferencesListBox.ItemsSource = locations
            .Select(location => new ReferenceListItem($"{Path.GetFileName(location.FilePath)}:{location.Position.Line + 1}", location))
            .ToArray();

        FlyoutBase.ShowAttachedFlyout(Editor);
    }

    // The review is in the Agent panel, on the right strip (T22): it shows the review and opens.
    private void OnOpenInReviewButtonClick(object? sender, RoutedEventArgs e)
    {
        App.GetService<AssistantPanelViewModel>().ShowReview();
        App.GetService<WorkbenchLayoutViewModel>().Open(ToolWindowCatalog.Assistant);
    }

    private void OnReferenceSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (ReferencesListBox.SelectedItem is not ReferenceListItem item)
        {
            return;
        }

        _files.NavigateToLocation(item.Location);
        ApplyPendingCaretTarget();

        FlyoutBase.GetAttachedFlyout(Editor)?.Hide();
        ReferencesListBox.SelectedItem = null;
    }

    // Clicking an outline node jumps the caret via the same
    // NavigateToLocation/ApplyPendingCaretTarget path OnReferenceSelected above already uses -
    // deliberately not a CodeEditor-owned SymbolNavigationRequested event, since the outline panel
    // isn't one of CodeEditor's own children and can't raise an event CodeEditor declares.
    private void OnOutlineSymbolSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (OutlineTreeView.SelectedItem is not LspDocumentSymbol symbol)
        {
            return;
        }

        if (DataContext is OpenFileTabViewModel tab)
        {
            _files.NavigateToLocation(new LspLocation(tab.FilePath, symbol.SelectionRange.Start));
            ApplyPendingCaretTarget();
        }

        OutlineTreeView.SelectedItem = null;
    }

    // Same NavigateToLocation/ApplyPendingCaretTarget path
    // OnOutlineSymbolSelected above already uses - clicking a breadcrumb segment jumps the caret
    // to that symbol's own selection range.
    private void OnBreadcrumbSegmentClicked(object? sender, LspDocumentSymbol symbol)
    {
        if (DataContext is OpenFileTabViewModel tab)
        {
            _files.NavigateToLocation(new LspLocation(tab.FilePath, symbol.SelectionRange.Start));
            ApplyPendingCaretTarget();
        }
    }

    private void OnFilesPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenFilesViewModel.SelectedTab))
        {
            Dispatcher.UIThread.Post(ApplyPendingCaretTarget);
        }
    }

    // Every open file's editor hears the same events; the caret target belongs to the selected file.
    private void ApplyPendingCaretTarget()
    {
        if (Editor.Document is null || !ReferenceEquals(_files.SelectedTab, DataContext)
            || _files.TakePendingCaretTarget() is not { } position)
        {
            return;
        }

        try
        {
            var offset = Editor.Document.GetOffset(position.Line + 1, position.Character + 1);
            Editor.CaretOffset = Math.Clamp(offset, 0, Editor.Document.TextLength);
            Editor.TextArea.Caret.BringCaretToView();
        }
        catch (ArgumentOutOfRangeException)
        {
            // Stale position from a file that's since changed on disk - nothing sensible to do but skip it.
        }
    }

    // Forwards the gutter's Accept/Reject into the same
    // PendingChange.SetDiffHunkSelection selection model the step-card checkboxes in Review drive,
    // so accepting/rejecting from either place stays in sync.
    private void OnDiffHunkActionRequested(object? sender, DiffHunkAcceptRejectEventArgs e)
    {
        if (DataContext is OpenFileTabViewModel tab)
        {
            tab.PendingChange?.SetDiffHunkSelection(e.Hunk, e.Accept);
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.ScrollToHunkRequested -= OnScrollToHunkRequested;
        }

        _viewModel = DataContext as OpenFileTabViewModel;

        if (_viewModel is not null)
        {
            _viewModel.ScrollToHunkRequested += OnScrollToHunkRequested;
        }
    }

    // DiffHunkGutterMargin.RebuildEntries already establishes
    // "ProposedStartLine, clamped to at least 1" as this editor's line-number convention for a
    // hunk (it can be a 0-based insertion point per DiffHunk's own doc comment) - reused here
    // rather than introducing a second interpretation of the same field.
    private void OnScrollToHunkRequested(DiffHunk hunk)
    {
        if (Editor.Document is null)
        {
            return;
        }

        var anchorLine = Math.Min(Math.Max(hunk.ProposedStartLine, 1), Editor.Document.LineCount);

        try
        {
            var offset = Editor.Document.GetOffset(anchorLine, 1);
            Editor.CaretOffset = Math.Clamp(offset, 0, Editor.Document.TextLength);
            Editor.TextArea.Caret.BringCaretToView();
        }
        catch (ArgumentOutOfRangeException)
        {
            // Stale hunk from a file that's since changed - nothing sensible to do but skip it.
        }
    }
}
