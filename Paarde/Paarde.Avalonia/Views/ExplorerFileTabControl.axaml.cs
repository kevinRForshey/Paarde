using System.IO;
using System.Linq;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Microsoft.Extensions.Logging;

using Paarde.Avalonia.Controls;
using Paarde.Avalonia.Helpers;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Helpers;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels;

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

        // GoToDefinition/FindReferences still need the page-level ExplorerViewModel
        // (cross-file navigation can open or activate a different tab), so they're forwarded up
        // via the same ancestor lookup TutorialDetailControl already uses to reach
        // TutorialViewModel.
        Editor.GoToDefinitionRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is not OpenFileTabViewModel tab || this.FindAncestorOfType<ExplorerView>()?.ViewModel is not { } explorerViewModel)
            {
                return;
            }

            await explorerViewModel.GoToDefinitionAsync(tab.FilePath, e.Position);
            ApplyPendingCaretTarget();
        }, "ExplorerFileTabControl.GoToDefinitionRequested");

        Editor.FindReferencesRequested += (_, e) => UiTask.Run(_logger, async () =>
        {
            if (DataContext is not OpenFileTabViewModel tab || this.FindAncestorOfType<ExplorerView>()?.ViewModel is not { } explorerViewModel)
            {
                return;
            }

            var locations = await explorerViewModel.FindReferencesAsync(tab.FilePath, e.Position);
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
        // Go to Symbol's outline and jump), same as Paarde.WinUI's ExplorerFileTabControl. Losing
        // focus only clears the caret readout: opening Go to Symbol from inside the editor moves
        // focus to the picker before the pick is made, so the outline and jump have to stay.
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
        textArea.LostFocus += (_, _) =>
        {
            if (_activeEditorContext.IsOwnedBy(this))
            {
                _activeEditorContext.SetCaretPosition(null);
            }
        };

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
    }

    private void ReleaseActiveEditor() => _activeEditorContext.Release(this);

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

    // Same ancestor lookup GoToDefinitionRequested/
    // FindReferencesRequested above already use to reach ExplorerViewModel - AssistantPanel lives
    // there, not on OpenFileTabViewModel, since every tab shares the one docked panel.
    private void OnOpenInReviewButtonClick(object? sender, RoutedEventArgs e)
    {
        this.FindAncestorOfType<ExplorerView>()?.ViewModel?.AssistantPanel.ShowReview();
    }

    private void OnReferenceSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (ReferencesListBox.SelectedItem is not ReferenceListItem item)
        {
            return;
        }

        if (this.FindAncestorOfType<ExplorerView>()?.ViewModel is { } explorerViewModel)
        {
            explorerViewModel.NavigateToLocation(item.Location);
            ApplyPendingCaretTarget();
        }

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

        if (DataContext is OpenFileTabViewModel tab && this.FindAncestorOfType<ExplorerView>()?.ViewModel is { } explorerViewModel)
        {
            explorerViewModel.NavigateToLocation(new LspLocation(tab.FilePath, symbol.SelectionRange.Start));
            ApplyPendingCaretTarget();
        }

        OutlineTreeView.SelectedItem = null;
    }

    // Same NavigateToLocation/ApplyPendingCaretTarget path
    // OnOutlineSymbolSelected above already uses - clicking a breadcrumb segment jumps the caret
    // to that symbol's own selection range.
    private void OnBreadcrumbSegmentClicked(object? sender, LspDocumentSymbol symbol)
    {
        if (DataContext is OpenFileTabViewModel tab && this.FindAncestorOfType<ExplorerView>()?.ViewModel is { } explorerViewModel)
        {
            explorerViewModel.NavigateToLocation(new LspLocation(tab.FilePath, symbol.SelectionRange.Start));
            ApplyPendingCaretTarget();
        }
    }

    private void ApplyPendingCaretTarget()
    {
        if (this.FindAncestorOfType<ExplorerView>()?.ViewModel.TakePendingCaretTarget() is not { } position || Editor.Document is null)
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
