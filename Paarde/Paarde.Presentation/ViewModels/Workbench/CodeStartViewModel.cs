using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels.Workbench;

// One recent file: the full path to open, and the path inside the project to show.
public sealed record RecentFileItem(string FullPath, string DisplayPath);

// specs/code-mode T9 (R2.3, R4.5, R7.2): the page Code mode's centre shows with no file open.
// Recent files are the files opened this session, newest first (there is no saved file history to
// read; an open file's path is enough to reopen it). With no project, it offers a folder instead.
public sealed partial class CodeStartViewModel : ObservableObject
{
    public const int MaxRecentFiles = 8;

    private readonly IRecentProjects _recentProjects;
    private readonly IWorkModeService _workMode;
    private readonly IWorkingDirectoryContext _workingDirectory;
    private readonly WorkbenchDocumentsViewModel _documents;
    private readonly WorkbenchLayoutViewModel _layout;
    private readonly QuickOpenViewModel _quickOpen;

    public CodeStartViewModel(
        IRecentProjects recentProjects,
        IWorkModeService workMode,
        IWorkingDirectoryContext workingDirectory,
        WorkbenchDocumentsViewModel documents,
        WorkbenchLayoutViewModel layout,
        QuickOpenViewModel quickOpen,
        OpenFilesViewModel files)
    {
        _recentProjects = recentProjects;
        _workMode = workMode;
        _workingDirectory = workingDirectory;
        _documents = documents;
        _layout = layout;
        _quickOpen = quickOpen;

        files.OpenTabs.CollectionChanged += OnOpenTabsChanged;
        foreach (var tab in files.OpenTabs)
        {
            Remember(tab.FilePath);
        }

        recentProjects.Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasRecentProjects));
        workingDirectory.Changed += _ => OnPropertyChanged(nameof(HasProject));
        workMode.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IWorkModeService.HasSeenCodeIntro))
            {
                OnPropertyChanged(nameof(ShowIntro));
            }
        };
    }

    public static string IntroText => "WorkMode_CodeIntro".Resolve();

    // R7.2: shown until dismissed, once for everyone (not per project).
    public bool ShowIntro => !_workMode.HasSeenCodeIntro;

    public bool HasProject => !string.IsNullOrWhiteSpace(_workingDirectory.CurrentPath);

    public ObservableCollection<RecentFileItem> RecentFiles { get; } = [];

    public bool HasRecentFiles => RecentFiles.Count > 0;

    public ObservableCollection<string> RecentProjects => _recentProjects.Items;

    public bool HasRecentProjects => RecentProjects.Count > 0;

    // Raised after the Agent window opens; the view moves the keyboard into its prompt box.
    public event EventHandler? FocusPromptRequested;

    [RelayCommand]
    private void OpenRecentFile(string? path)
    {
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            _documents.OpenFile(path);
        }
        else if (path is not null)
        {
            // Moved or deleted since: drop it rather than fail on the next click too.
            Forget(path);
            OnPropertyChanged(nameof(HasRecentFiles));
        }
    }

    [RelayCommand]
    private void GoToFile() => _quickOpen.OpenCommand.Execute(null);

    [RelayCommand]
    private void AskAgent()
    {
        _layout.Open(ToolWindowCatalog.Assistant);
        FocusPromptRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task OpenFolderAsync() => _recentProjects.PickAndOpenAsync();

    [RelayCommand]
    private Task OpenRecentProjectAsync(string? path) =>
        string.IsNullOrEmpty(path) ? Task.CompletedTask : _recentProjects.OpenAsync(path);

    [RelayCommand]
    private Task DismissIntroAsync() => _workMode.DismissCodeIntroAsync();

    private void OnOpenTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var tab in e.NewItems?.OfType<OpenFileTabViewModel>() ?? [])
        {
            Remember(tab.FilePath);
        }
    }

    private void Forget(string path)
    {
        foreach (var item in RecentFiles.Where(f => f.FullPath == path).ToList())
        {
            RecentFiles.Remove(item);
        }
    }

    private void Remember(string path)
    {
        Forget(path);
        var root = _workingDirectory.CurrentPath;
        var display = !string.IsNullOrEmpty(root) && path.StartsWith(root, StringComparison.Ordinal)
            ? Path.GetRelativePath(root, path)
            : path;
        RecentFiles.Insert(0, new RecentFileItem(path, display));
        while (RecentFiles.Count > MaxRecentFiles)
        {
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        }

        OnPropertyChanged(nameof(HasRecentFiles));
    }
}
