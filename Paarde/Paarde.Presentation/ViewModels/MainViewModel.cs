using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Presentation.ViewModels.Flow;
using Paarde.Core.Git;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;
using Paarde.Presentation.ViewModels.Readiness;

namespace Paarde.Presentation.ViewModels;

// The guided flow's Project step (the app's landing page): two cards, "Open an existing project"
// and "Start a new project" (parent folder + name, optional git init and specs/ folder), and the
// recent projects under them. Once a project is open the big button pulses "Continue →".
public partial class MainViewModel : ObservableRecipient, INavigationAware, IFlowStepPage
{
    private const int MaxRecentProjects = 6;

    private readonly IRunSessionStore _runSessionStore;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly PromptViewModel _promptViewModel;
    private readonly IFlowCoordinator _coordinator;
    private readonly IFolderPickerService _folderPicker;
    private readonly IGitService _git;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewProjectPath))]
    [NotifyCanExecuteChangedFor(nameof(CreateProjectCommand))]
    private string newProjectParent = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewProjectPath))]
    [NotifyCanExecuteChangedFor(nameof(CreateProjectCommand))]
    private string newProjectName = string.Empty;

    [ObservableProperty]
    private bool newProjectInitGit = true;

    [ObservableProperty]
    private bool newProjectCreateSpecsFolder = true;

    [ObservableProperty]
    private bool showNewProjectForm;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string flowPrimaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? flowPrimaryCommand;

    [ObservableProperty]
    private bool flowPrimaryIsNavigationOnly;

    [ObservableProperty]
    private string? flowStatus;

    [ObservableProperty]
    private string? flowInstruction;

    [ObservableProperty]
    private string? flowHelp;

    [ObservableProperty]
    private bool flowPrimaryPulse;

    public ObservableCollection<string> RecentProjects { get; } = new();

    // specs/ease-of-use R1: the Ready to go card, shown once a project is open.
    public ReadinessViewModel? Readiness { get; }

    private readonly ILogger<MainViewModel> _logger;

    public MainViewModel(
        IRunSessionStore runSessionStore,
        ILocalSettingsService localSettingsService,
        PromptViewModel promptViewModel,
        IFlowCoordinator coordinator,
        IFolderPickerService folderPicker,
        IGitService git,
        HowItWorksViewModel howItWorks,
        ILogger<MainViewModel>? logger = null,
        ReadinessViewModel? readiness = null)
    {
        _logger = logger ?? NullLogger<MainViewModel>.Instance;
        Readiness = readiness;
        HowItWorks = howItWorks;
        _runSessionStore = runSessionStore;
        _localSettingsService = localSettingsService;
        _promptViewModel = promptViewModel;
        _coordinator = coordinator;
        _folderPicker = folderPicker;
        _git = git;

        RecentProjects.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRecentProjects));
        coordinator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IFlowCoordinator.WorkingDirectoryPath))
            {
                OnPropertyChanged(nameof(HasProject));
                OnPropertyChanged(nameof(ProjectName));
                OnPropertyChanged(nameof(ProjectPath));
                UpdatePrimary();
            }
        };
        UpdatePrimary();
    }

    public FlowStep FlowStep => FlowStep.Folder;

    // R9.1: the How Paarde works card above the two choices.
    public HowItWorksViewModel HowItWorks { get; }

    public bool HasRecentProjects => RecentProjects.Count > 0;

    public bool HasProject => !string.IsNullOrWhiteSpace(_coordinator.WorkingDirectoryPath);

    public string ProjectName => HasProject ? Path.GetFileName(_coordinator.WorkingDirectoryPath.TrimEnd('/', '\\')) : string.Empty;

    public string ProjectPath => _coordinator.WorkingDirectoryPath;

    public string NewProjectPath =>
        string.IsNullOrWhiteSpace(NewProjectParent) || string.IsNullOrWhiteSpace(NewProjectName)
            ? string.Empty
            : Path.Combine(NewProjectParent, NewProjectName.Trim());

    public void OnNavigatedTo(object parameter)
    {
        ErrorMessage = string.Empty;
        RecentProjects.Clear();
        _ = HowItWorks.LoadAsync();

        // Newest first: the prompt panel's recent folders, then folders past runs used.
        var paths = _promptViewModel.RecentWorkingDirectories
            .Concat(_runSessionStore.ListSessions().Select(s => s.WorkingDirectoryPath))
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxRecentProjects);
        foreach (var path in paths)
        {
            RecentProjects.Add(path);
        }

        UpdatePrimary();
    }

    public void OnNavigatedFrom()
    {
    }

    [RelayCommand]
    private async Task OpenExistingAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (folder != null)
        {
            await SetProjectAsync(folder);
        }
    }

    [RelayCommand]
    private Task OpenRecentProjectAsync(string? path) =>
        string.IsNullOrWhiteSpace(path) ? Task.CompletedTask : SetProjectAsync(path);

    [RelayCommand]
    private void ToggleNewProject()
    {
        ErrorMessage = string.Empty;
        ShowNewProjectForm = !ShowNewProjectForm;
        UpdatePrimary();
    }

    [RelayCommand]
    private async Task BrowseNewProjectParentAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (folder != null)
        {
            NewProjectParent = folder;
        }
    }

    private bool CanCreateProject() => NewProjectPath.Length > 0 && NewProjectName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    [RelayCommand(CanExecute = nameof(CanCreateProject))]
    private async Task CreateProjectAsync()
    {
        ErrorMessage = string.Empty;
        var path = NewProjectPath;
        try
        {
            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
            {
                ErrorMessage = $"{path} already exists and isn't empty. Pick another name, or open it as an existing project.";
                return;
            }

            Directory.CreateDirectory(path);
            if (NewProjectCreateSpecsFolder)
            {
                Directory.CreateDirectory(Path.Combine(path, "specs"));
            }

            if (NewProjectInitGit)
            {
                var result = await _git.InitAsync(path);
                if (!result.Succeeded)
                {
                    ErrorMessage = $"The project was created, but git init failed: {result.Message}";
                }
            }

            NewProjectName = string.Empty;
            ShowNewProjectForm = false;
            await SetProjectAsync(path);
        }
        // Boundary: creating a project writes files and runs git init. Logged, and shown on the page.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Creating the project failed.");
            ErrorMessage = $"Couldn't create the project: {ex.Message}";
        }
    }

    private async Task SetProjectAsync(string path)
    {
        _promptViewModel.WorkingDirectoryPath = path;
        await _localSettingsService.SaveSettingAsync(WorkingDirectorySettingsKeys.WorkingDirectory, path);
        UpdatePrimary();
    }

    [RelayCommand]
    private void Continue() => _coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Next);

    private void UpdatePrimary()
    {
        FlowPrimaryPulse = false;
        if (ShowNewProjectForm)
        {
            FlowPrimaryLabel = "Create project";
            FlowPrimaryCommand = CreateProjectCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowInstruction = "Start a new project.";
            FlowHelp = "Pick where it goes and give it a name.";
        }
        else if (!HasProject)
        {
            FlowPrimaryLabel = "Open a project…";
            FlowPrimaryCommand = OpenExistingCommand;
            FlowPrimaryIsNavigationOnly = false;
            FlowInstruction = "Open a project, or start a new one.";
            FlowHelp = "A project is the folder the agent works in.";
        }
        else
        {
            FlowPrimaryLabel = "Continue →";
            FlowPrimaryCommand = ContinueCommand;
            FlowPrimaryIsNavigationOnly = true;
            FlowPrimaryPulse = true;
            FlowInstruction = $"{ProjectName} is open.";
            FlowHelp = "Continue to choose what to build, or open a different project.";
        }

        FlowStatus = FlowHelp;
    }
}
