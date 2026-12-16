using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

using Paarde.Presentation.Contracts.Services;

using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Core.Models;
using Paarde.Core.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Presentation.ViewModels;

// Project explorer: the file tree and the Agent panel. specs/passenger-style-shell T20 moved the
// tree into ExplorerTreeViewModel (shared with the Project tool window); T21 moved the open files
// into OpenFilesViewModel (Files), which the Avalonia shell shows as centre tabs. WinUI still shows
// them on this page, through the forwarders below, until it gets centre tabs (T23).
public partial class ExplorerViewModel : ObservableObject, INavigationAware, IConfirmNavigationAway
{
    private readonly IPromptResultStore _promptResultStore;
    private readonly ILanguageServerSessionManager _languageServerSessionManager;
    private readonly ILogger<ExplorerViewModel> _logger;

    // The names this page re-raises when Files raises them, so bindings to the forwarders update.
    private static readonly HashSet<string?> ForwardedProperties =
    [
        nameof(OpenFilesViewModel.SelectedTab),
        nameof(OpenFilesViewModel.HasOpenTabs),
        nameof(OpenFilesViewModel.HasSecondaryGroupTabs),
        nameof(OpenFilesViewModel.IsMruSwitcherOpen),
        nameof(OpenFilesViewModel.MruSwitcherHighlighted),
    ];

    // The folder, its file tree and the tree's selection (T20).
    public ExplorerTreeViewModel Tree { get; }

    // The open files (T21), the same ones whichever page or window opened them.
    public OpenFilesViewModel Files { get; }

    // The docked Agent panel. Its review follows this page's selected file while the page is open.
    public AssistantPanelViewModel AssistantPanel { get; }

    public ExplorerViewModel(
        ILocalSettingsService localSettingsService,
        IPromptResultStore promptResultStore,
        ILlmRunner llmRunner,
        IFileChangeApplyService fileChangeApplyService,
        IDialogService dialogService,
        ILanguageServerSessionManager languageServerSessionManager,
        IFolderPickerService folderPickerService,
        AssistantPanelViewModel assistantPanel,
        IUiDispatcher uiDispatcher,
        ILogger<ExplorerViewModel>? logger = null,
        IFlowCoordinator? flowCoordinator = null,
        ExplorerTreeViewModel? tree = null,
        OpenFilesViewModel? files = null)
    {
        _promptResultStore = promptResultStore;
        _languageServerSessionManager = languageServerSessionManager;
        _logger = logger ?? NullLogger<ExplorerViewModel>.Instance;

        // DI passes the shared singletons; a test without them gets its own.
        Tree = tree ?? new ExplorerTreeViewModel(localSettingsService, promptResultStore, folderPickerService, flowCoordinator: flowCoordinator);
        AssistantPanel = assistantPanel;
        Files = files ?? new OpenFilesViewModel(llmRunner, fileChangeApplyService, dialogService, languageServerSessionManager, uiDispatcher, Tree, assistantPanel.Review, results: promptResultStore);

        Tree.FileSelected += OnTreeFileSelected;
        Files.PropertyChanged += OnFilesPropertyChanged;
    }

    // Forwarders to Files (T21), for WinUI's Explorer page and the tests written against this page.
    public ObservableCollection<OpenFileTabViewModel> OpenTabs => Files.OpenTabs;

    public OpenFileTabViewModel? SelectedTab
    {
        get => Files.SelectedTab;
        set => Files.SelectedTab = value;
    }

    public bool HasOpenTabs => Files.HasOpenTabs;

    public ObservableCollection<OpenFileTabViewModel> PrimaryGroupTabs => Files.PrimaryGroupTabs;

    public ObservableCollection<OpenFileTabViewModel> SecondaryGroupTabs => Files.SecondaryGroupTabs;

    public bool HasSecondaryGroupTabs => Files.HasSecondaryGroupTabs;

    public bool IsMruSwitcherOpen => Files.IsMruSwitcherOpen;

    public ObservableCollection<OpenFileTabViewModel> MruSwitcherItems => Files.MruSwitcherItems;

    public OpenFileTabViewModel? MruSwitcherHighlighted => Files.MruSwitcherHighlighted;

    public IAsyncRelayCommand CloseSelectedTabCommand => Files.CloseSelectedTabCommand;

    public void OpenMruSwitcher() => Files.OpenMruSwitcher();

    public void AdvanceMruSwitcher() => Files.AdvanceMruSwitcher();

    public void CommitMruSwitcher() => Files.CommitMruSwitcher();

    public Task GoToDefinitionAsync(string filePath, LspPosition position) => Files.GoToDefinitionAsync(filePath, position);

    public Task<IReadOnlyList<LspLocation>> FindReferencesAsync(string filePath, LspPosition position) => Files.FindReferencesAsync(filePath, position);

    public void NavigateToLocation(LspLocation location) => Files.NavigateToLocation(location);

    public LspPosition? TakePendingCaretTarget() => Files.TakePendingCaretTarget();

    // IConfirmNavigationAway: the open files' unsaved edits.
    public bool HasUnsavedChanges => Files.HasUnsavedChanges;

    // WinUI's Explorer page collapses its panes for zen mode; the view owns the columns, so this
    // only raises.
    public event Action? ZenModeToggled;

    [RelayCommand]
    private void ToggleZenMode() => ZenModeToggled?.Invoke();

    private void OnFilesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ForwardedProperties.Contains(e.PropertyName))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }

    // A file chosen in the tree opens (or comes forward) as its own tab.
    private void OnTreeFileSelected(string filePath) => Files.Open(filePath);

    // Async void because INavigationAware.OnNavigatedTo returns void; a corrupt settings file is
    // logged rather than thrown out of the navigation.
    public async void OnNavigatedTo(object parameter)
    {
        try
        {
            await Tree.LoadAsync();

            // StartAllAsync picks the languages the folder uses and skips missing servers.
            if (!string.IsNullOrWhiteSpace(Tree.WorkingDirectoryPath) && Directory.Exists(Tree.WorkingDirectoryPath))
            {
                await _languageServerSessionManager.StartAllAsync(Tree.WorkingDirectoryPath);
            }

            // Quick Open sends the file's absolute path (WinUI; Avalonia opens it as a centre tab).
            if (parameter is string filePath && File.Exists(filePath))
            {
                Files.Open(filePath);
            }

            // Spec ToDo sends the spec file and the item's line (specs/spec-todo R3.9).
            else if (parameter is LspLocation location && File.Exists(location.FilePath))
            {
                Files.NavigateToLocation(location);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            _logger.LogError(ex, "Failed to load the saved working directory while navigating to the Explorer page.");
        }
    }

    // Called when the Explorer tab closes (the view model isn't reused after): the page lets go of
    // the shared tree and files (T20). The open files stay open, and they, not this page, open a
    // run's files and pick the review's file (T22 follow-ups).
    public void OnNavigatedFrom()
    {
        Tree.FileSelected -= OnTreeFileSelected;
        Files.PropertyChanged -= OnFilesPropertyChanged;
    }
}
