using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Paarde.Core.Contracts.Services;
using Paarde.Core.Helpers;
using Paarde.Core.Models;
using Paarde.Core.ViewModels;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels;

// specs/tool-window-shell T21 (R6.3): the files open in the editor, taken out of
// ExplorerViewModel so they can be centre tabs (WorkbenchDocumentsViewModel shows each one as a
// FileDocument) whether or not the Explorer page is open. A singleton: the Project tool window,
// Quick Open, review links and Go to Definition all open files here, and there's one place a file
// can be open, so its unsaved edits live in one tab. The Explorer page forwards to this until WinUI
// gets centre tabs (T23).
public partial class OpenFilesViewModel : ObservableObject
{
    private readonly ILlmRunner _llmRunner;
    private readonly IFileChangeApplyService _fileChangeApplyService;
    private readonly IDialogService _dialogService;
    private readonly ILanguageServerSessionManager _languageServerSessionManager;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger<OpenFilesViewModel> _logger;

    // Set by NavigateToLocation, taken once by the target tab's editor after its content has loaded
    // (a cross-file jump only reaches the editor's text once the new tab's binding runs).
    private LspPosition? _pendingCaretTarget;

    // Most-recently-activated order, for the Ctrl+Tab switcher (newest first).
    private readonly List<OpenFileTabViewModel> _mruOrder = [];

    public OpenFilesViewModel(
        ILlmRunner llmRunner,
        IFileChangeApplyService fileChangeApplyService,
        IDialogService dialogService,
        ILanguageServerSessionManager languageServerSessionManager,
        IUiDispatcher uiDispatcher,
        ExplorerTreeViewModel tree,
        TutorialViewModel? review = null,
        ILogger<OpenFilesViewModel>? logger = null,
        IPromptResultStore? results = null,
        IEnumerable<TutorialViewModel>? moreReviews = null)
    {
        _llmRunner = llmRunner;
        _fileChangeApplyService = fileChangeApplyService;
        _dialogService = dialogService;
        _languageServerSessionManager = languageServerSessionManager;
        _uiDispatcher = uiDispatcher;
        _logger = logger ?? NullLogger<OpenFilesViewModel>.Instance;
        Tree = tree;

        // R6.3: a review's "View in diff" or "Show lines" opens the file, wherever the review is.
        // T22 follow-ups: the review shows the selected file's proposed change, and its file list
        // opens the file it picks. Both were the Explorer page's, so they only worked while it was
        // open; the centre tabs are always there.
        // specs/code-mode T5: DI passes both agent sessions' reviews (moreReviews is the Code one).
        foreach (var each in new[] { review }.Concat(moreReviews ?? []).OfType<TutorialViewModel>().Distinct())
        {
            each.FileLinkRequested += OnReviewLinkRequested;
            each.FileFocusRequested += OnReviewFileFocusRequested;
            each.AttachOpenFiles(this);
        }

        // T22 follow-up: a run's files open as tabs with their proposed changes, whatever page is open.
        if (results is not null)
        {
            results.Files.CollectionChanged += OnResultFilesChanged;
        }

        // specs/code-mode T5 (R5.10): DI passes the active mode's results, so a gutter shows only that
        // mode's proposals. On a switch each open tab's gutter is re-pointed; no file is re-read.
        if (results is IActivePromptResults active)
        {
            active.Switched += (_, _) => RepointPendingChanges(active.Files);
        }

        _languageServerSessionManager.DiagnosticsPublished += OnDiagnosticsPublished;
        OpenTabs.CollectionChanged += (_, e) =>
        {
            OnPropertyChanged(nameof(HasOpenTabs));
            foreach (var tab in e.OldItems?.OfType<OpenFileTabViewModel>() ?? [])
            {
                tab.Saved -= OnTabSaved;
            }

            foreach (var tab in e.NewItems?.OfType<OpenFileTabViewModel>() ?? [])
            {
                tab.Saved += OnTabSaved;
            }
        };
        SecondaryGroupTabs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSecondaryGroupTabs));
    }

    // The folder the files belong to (and that a proposed change's relative path is resolved in).
    public ExplorerTreeViewModel Tree { get; }

    // Every open file, each with its own content, unsaved edits, outline and diagnostics.
    public ObservableCollection<OpenFileTabViewModel> OpenTabs { get; } = new();

    // The file the user is on. The review follows it (TutorialViewModel.AttachOpenFiles).
    [ObservableProperty]
    private OpenFileTabViewModel? selectedTab;

    public bool HasOpenTabs => OpenTabs.Count > 0;

    public bool HasUnsavedChanges => OpenTabs.Any(tab => tab.IsDirty);

    // Asks the front end to bring a file's tab forward (a centre tab in Avalonia). Opening a file
    // without showing it (a new prompt result while the Explorer page is open) only selects it here,
    // so the page the user is on stays in front.
    public event Action<OpenFileTabViewModel>? ShowRequested;

    // specs/code-mode T21 (R9.3): any open file was saved.
    public event Action<OpenFileTabViewModel>? FileSaved;

    private void OnTabSaved(OpenFileTabViewModel tab) => FileSaved?.Invoke(tab);

    // WinUI's Explorer page groups (split right) and pins tabs; the Avalonia centre doesn't yet
    // (T21 follow-up). Real collections, not projections, so a tab strip can reorder them.
    public ObservableCollection<OpenFileTabViewModel> PrimaryGroupTabs { get; } = new();

    public ObservableCollection<OpenFileTabViewModel> SecondaryGroupTabs { get; } = new();

    public bool HasSecondaryGroupTabs => SecondaryGroupTabs.Count > 0;

    [ObservableProperty]
    private bool isMruSwitcherOpen;

    public ObservableCollection<OpenFileTabViewModel> MruSwitcherItems { get; } = new();

    [ObservableProperty]
    private OpenFileTabViewModel? mruSwitcherHighlighted;

    // A proposed change's path is relative to the project the tree shows.
    public string ResolveFullPath(string relativePath) => Tree.ResolveFullPath(relativePath);

    // Opens a file (or selects it if it's open) and, unless show is false, brings its tab forward.
    // An open tab keeps the proposed change it already has rather than letting a later open
    // replace it.
    // select false opens it in the background: the selected tab (which the review follows) stays.
    public OpenFileTabViewModel Open(string filePath, ProposedFileChangeViewModel? pendingChange = null, bool show = true, bool select = true)
    {
        var tab = OpenTabs.FirstOrDefault(t => string.Equals(t.FilePath, filePath, StringComparison.Ordinal));
        if (tab is not null)
        {
            tab.PendingChange ??= pendingChange;
        }
        else
        {
            var content = FileContentReader.ReadOrEmpty(filePath);
            tab = new OpenFileTabViewModel(filePath, content, Tree.ProjectFolder, _fileChangeApplyService, _llmRunner, _languageServerSessionManager)
            {
                PendingChange = pendingChange,
            };

            var created = tab;
            created.PinToggled += () => OnTabPinToggled(created);
            created.SplitRightRequested += () => OnTabSplitRightRequested(created);
            created.MoveLeftRequested += () => OnTabMoveLeftRequested(created);

            OpenTabs.Add(created);
            PrimaryGroupTabs.Add(created);
            _ = NotifyOpenedAsync(filePath, content);
        }

        if (select || show)
        {
            SelectedTab = tab;
        }

        if (show)
        {
            ShowRequested?.Invoke(tab);
        }

        return tab;
    }

    // The language servers start with the first file opened in a folder (they used to start with
    // the Explorer page); StartAllAsync does nothing when they already run for that folder.
    private async Task NotifyOpenedAsync(string filePath, string content)
    {
        try
        {
            var folder = Tree.ProjectFolder;
            if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            {
                await _languageServerSessionManager.StartAllAsync(folder);
            }

            await _languageServerSessionManager.NotifyDocumentOpenedAsync(filePath, content);
        }
        // Boundary: language servers are other processes; a failure only costs this file's
        // diagnostics and navigation.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not tell the language servers that {FilePath} opened.", filePath);
        }
    }

    // Closing a file with unsaved edits asks first, since closing (unlike switching tabs) throws
    // them away. Returns whether the tab closed. The left neighbour (else the next) is selected.
    public async Task<bool> CloseAsync(OpenFileTabViewModel tab)
    {
        if (!OpenTabs.Contains(tab))
        {
            return false;
        }

        if (tab.IsDirty)
        {
            var discard = await _dialogService.ConfirmAsync(
                "Explorer_CloseDirtyTabConfirmTitle".Resolve(),
                "Explorer_CloseDirtyTabConfirmMessage".Resolve(),
                "Explorer_CloseDirtyTabConfirmButton".Resolve(),
                "Explorer_CloseDirtyTabCancelButton".Resolve());

            if (!discard)
            {
                return false;
            }
        }

        var index = OpenTabs.IndexOf(tab);
        var wasSelected = ReferenceEquals(SelectedTab, tab);
        OpenTabs.Remove(tab);
        GroupCollectionFor(tab).Remove(tab);
        _mruOrder.Remove(tab);

        // Does nothing when no server runs for this language.
        _ = _languageServerSessionManager.NotifyDocumentClosedAsync(tab.FilePath);

        if (wasSelected)
        {
            SelectedTab = OpenTabs.Count == 0 ? null : OpenTabs[Math.Min(index, OpenTabs.Count - 1)];
        }

        return true;
    }

    [RelayCommand(CanExecute = nameof(CanCloseSelectedTab))]
    private async Task CloseSelectedTabAsync()
    {
        if (SelectedTab is { } tab)
        {
            await CloseAsync(tab);
        }
    }

    private bool CanCloseSelectedTab() => SelectedTab is not null;

    partial void OnSelectedTabChanged(OpenFileTabViewModel? value)
    {
        CloseSelectedTabCommand.NotifyCanExecuteChanged();

        if (value is not null)
        {
            _mruOrder.Remove(value);
            _mruOrder.Insert(0, value);
        }
    }

    private void OnReviewLinkRequested(ProposedFileChangeViewModel change, DiffHunk? hunk)
    {
        var tab = Open(ResolveFullPath(change.FilePath), change);
        if (hunk is not null)
        {
            tab.RequestScrollTo(hunk);
        }
    }

    private ObservableCollection<OpenFileTabViewModel> GroupCollectionFor(OpenFileTabViewModel tab) =>
        tab.TabGroup == 1 ? SecondaryGroupTabs : PrimaryGroupTabs;

    // Pinning moves a tab to just after the other pinned tabs in its group; unpinning leaves it.
    private void OnTabPinToggled(OpenFileTabViewModel tab)
    {
        if (!tab.IsPinned)
        {
            return;
        }

        var group = GroupCollectionFor(tab);
        var currentIndex = group.IndexOf(tab);
        if (currentIndex < 0)
        {
            return;
        }

        var targetIndex = group.Count(t => t.IsPinned) - 1;
        if (targetIndex != currentIndex)
        {
            group.Move(currentIndex, targetIndex);
        }
    }

    // "Split right" is a one-way move into the second group (split view, not tiling).
    private void OnTabSplitRightRequested(OpenFileTabViewModel tab)
    {
        if (tab.TabGroup == 1)
        {
            return;
        }

        PrimaryGroupTabs.Remove(tab);
        tab.TabGroup = 1;
        SecondaryGroupTabs.Add(tab);
    }

    // Back from the split into the first group, after its pinned tabs if it's pinned.
    private void OnTabMoveLeftRequested(OpenFileTabViewModel tab)
    {
        if (tab.TabGroup == 0)
        {
            return;
        }

        SecondaryGroupTabs.Remove(tab);
        tab.TabGroup = 0;
        PrimaryGroupTabs.Insert(tab.IsPinned ? PrimaryGroupTabs.Count(t => t.IsPinned) : PrimaryGroupTabs.Count, tab);
    }

    // A run's new files open in the background with their proposed changes, so the page the user
    // is on stays in front and the review keeps the file they picked.
    private void OnResultFilesChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is null)
        {
            return;
        }

        foreach (ProposedFileChangeViewModel change in e.NewItems)
        {
            Open(ResolveFullPath(change.FilePath), change, show: false, select: false);
        }
    }

    private void RepointPendingChanges(IEnumerable<ProposedFileChangeViewModel> proposals)
    {
        var byPath = new Dictionary<string, ProposedFileChangeViewModel>(StringComparer.Ordinal);
        foreach (var change in proposals)
        {
            byPath.TryAdd(ResolveFullPath(change.FilePath), change);
        }

        foreach (var tab in OpenTabs)
        {
            tab.PendingChange = byPath.GetValueOrDefault(tab.FilePath);
        }
    }

    // The review's file list picks a file: its tab is selected (not brought forward, since the user
    // is on the review), scrolled to the hunk when there is one.
    private void OnReviewFileFocusRequested(ProposedFileChangeViewModel change, DiffHunk? hunk)
    {
        var tab = Open(ResolveFullPath(change.FilePath), change, show: false);
        if (hunk is not null)
        {
            tab.RequestScrollTo(hunk);
        }
    }

    // Ctrl+Tab: the first press highlights the previous file, as in every mainstream editor.
    public void OpenMruSwitcher()
    {
        if (_mruOrder.Count == 0)
        {
            return;
        }

        MruSwitcherItems.Clear();
        foreach (var tab in _mruOrder)
        {
            MruSwitcherItems.Add(tab);
        }

        MruSwitcherHighlighted = MruSwitcherItems.Count > 1 ? MruSwitcherItems[1] : MruSwitcherItems[0];
        IsMruSwitcherOpen = true;
    }

    public void AdvanceMruSwitcher()
    {
        if (MruSwitcherItems.Count == 0)
        {
            return;
        }

        var currentIndex = MruSwitcherHighlighted is null ? -1 : MruSwitcherItems.IndexOf(MruSwitcherHighlighted);
        MruSwitcherHighlighted = MruSwitcherItems[(currentIndex + 1) % MruSwitcherItems.Count];
    }

    public void CommitMruSwitcher()
    {
        if (MruSwitcherHighlighted is not null)
        {
            SelectedTab = MruSwitcherHighlighted;
        }

        IsMruSwitcherOpen = false;
    }

    // Raised on the server's reading thread, so it's marshaled to the UI thread. A push for a file
    // that isn't open is dropped.
    private void OnDiagnosticsPublished(string filePath, IReadOnlyList<LspDiagnostic> publishedDiagnostics) =>
        _uiDispatcher.Post(() =>
        {
            var tab = OpenTabs.FirstOrDefault(t => string.Equals(t.FilePath, filePath, StringComparison.Ordinal));
            if (tab is not null)
            {
                tab.Diagnostics = publishedDiagnostics;
            }
        });

    // Go to Definition jumps to the first result (no picker for the usual single result).
    public async Task GoToDefinitionAsync(string filePath, LspPosition position)
    {
        try
        {
            var locations = await _languageServerSessionManager.GetDefinitionAsync(filePath, position);
            if (locations.Count > 0)
            {
                NavigateToLocation(locations[0]);
            }
        }
        // Boundary: language-server requests cross a process boundary; a failure only means no jump.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Go-to-definition failed for {FilePath}.", filePath);
        }
    }

    // Find References returns every result for the editor's flyout to list.
    public async Task<IReadOnlyList<LspLocation>> FindReferencesAsync(string filePath, LspPosition position)
    {
        try
        {
            return await _languageServerSessionManager.GetReferencesAsync(filePath, position);
        }
        // Boundary: language-server requests cross a process boundary; a failure only means no references.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Find-references failed for {FilePath}.", filePath);
            return Array.Empty<LspLocation>();
        }
    }

    // Opens (or shows) the file and leaves the caret position for its editor to take. The tree's
    // highlighted row follows, when the file is in the loaded tree.
    public void NavigateToLocation(LspLocation location)
    {
        _pendingCaretTarget = location.Position;
        Open(location.FilePath);
        Tree.Reveal(location.FilePath);
    }

    public LspPosition? TakePendingCaretTarget()
    {
        var target = _pendingCaretTarget;
        _pendingCaretTarget = null;
        return target;
    }
}
