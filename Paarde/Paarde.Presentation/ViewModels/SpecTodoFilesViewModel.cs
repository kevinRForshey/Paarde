using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.Logging;

using Paarde.Core.Helpers;
using Paarde.Core.SpecTodo;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;
using Paarde.Presentation.ViewModels.SpecTodo;

namespace Paarde.Presentation.ViewModels;

// What the files pane needs from the ToDo page: the open and selected spec, and the two actions
// that can close or replace the open spec (so the page can ask about unsaved edits first).
internal interface ISpecTodoFilesHost
{
    string? OpenSpecPath { get; }

    string? SelectedSpecPath { get; }

    // A file was picked in the tree or with Browse…; completes once it is open (or refused).
    Task OpenFileAsync(SpecFileOption file);

    void SaveSettings();

    // "Choose Folder…" or "Use Working Directory": null means the working directory.
    Task SetSpecFolderAsync(string? folder);
}

// The ToDo page's spec-file pane (specs/spec-todo R2): every Markdown file under the spec folder
// (the chosen one, else the working directory) as a filterable folder tree, plus files opened
// with Browse… that discovery doesn't find.
public partial class SpecTodoFilesViewModel : ObservableObject
{
    private static readonly FilePickerRequest BrowseRequest = new(
        "Open a spec",
        AllowMultiple: false,
        [new FileTypeFilter("Markdown", [".md", ".markdown"])]);

    private readonly IFilePickerService _filePickerService;
    private readonly IFolderPickerService _folderPickerService;
    private readonly ILogger _logger;
    private readonly ISpecTodoFilesHost _host;

    // Folders the user collapsed (relative paths); in memory only.
    private readonly HashSet<string> _collapsedFolders = new(StringComparer.Ordinal);
    private SpecTodoWorkspaceState _state = new();
    private string _workingDirectory = string.Empty;
    private bool _syncing;

    // The folder the tree lists: the chosen spec folder, else the working directory.
    [ObservableProperty]
    private string specFolderPath = string.Empty;

    [ObservableProperty]
    private SpecFileNodeViewModel? selectedSpecNode;

    [ObservableProperty]
    private string specFileFilter = string.Empty;

    [ObservableProperty]
    private string specFileCountText = string.Empty;

    internal SpecTodoFilesViewModel(IFilePickerService filePickerService, IFolderPickerService folderPickerService, ILogger logger, ISpecTodoFilesHost host)
    {
        _filePickerService = filePickerService;
        _folderPickerService = folderPickerService;
        _logger = logger;
        _host = host;
    }

    public ObservableCollection<SpecFileOption> AvailableSpecs { get; } = new();

    // AvailableSpecs as a folder tree (filtered by SpecFileFilter).
    public ObservableCollection<SpecFileNodeViewModel> SpecTree { get; } = new();

    public bool HasCustomSpecFolder => _state.SpecFolder is not null;

    internal bool SpecFolderExists => !string.IsNullOrWhiteSpace(SpecFolderPath) && Directory.Exists(SpecFolderPath);

    // ---------------------------------------------------------------- page hooks

    // A different working directory: its remembered spec folder, nothing collapsed, no filter.
    internal void Reset(SpecTodoWorkspaceState state, string workingDirectory)
    {
        _state = state;
        _workingDirectory = workingDirectory;
        UseFolder(state.SpecFolder);
    }

    // Records the chosen folder (null: the working directory) and starts its tree afresh.
    internal void UseFolder(string? folder)
    {
        _state.SpecFolder = folder;
        _collapsedFolders.Clear();
        _syncing = true;
        try
        {
            SpecFileFilter = string.Empty;
        }
        finally
        {
            _syncing = false;
        }

        // The chosen folder when it still exists, else the working directory.
        SpecFolderPath = folder is not null && Directory.Exists(folder) ? folder : _workingDirectory;
        OnPropertyChanged(nameof(HasCustomSpecFolder));
        UseWorkingDirectoryFolderCommand.NotifyCanExecuteChanged();
    }

    internal void Clear()
    {
        AvailableSpecs.Clear();
        RebuildTree();
    }

    // Re-discovers the folder's specs, keeping Browse… files and the open spec in the list.
    // False when the folder changed while discovering (the newer refresh wins).
    internal async Task<bool> RefreshAsync()
    {
        var folder = SpecFolderPath;
        IReadOnlyList<string> discovered;
        try
        {
            discovered = await Task.Run(() => SpecFileDiscovery.DiscoverAll(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Spec discovery failed in {Directory}.", folder);
            discovered = [];
        }

        if (!SpecPaths.Same(folder, SpecFolderPath))
        {
            return false;
        }

        var paths = discovered.ToList();
        var open = _host.OpenSpecPath;
        foreach (var extra in _state.ExtraSpecPaths.Where(File.Exists).Append(open))
        {
            if (extra is not null && !paths.Any(d => SpecPaths.Same(d, extra)))
            {
                paths.Add(extra);
            }
        }

        AvailableSpecs.Clear();
        foreach (var path in paths)
        {
            AvailableSpecs.Add(new SpecFileOption(path, Display(path)));
        }

        RebuildTree();
        return true;
    }

    internal SpecFileOption? Find(string? path) =>
        path is null ? null : AvailableSpecs.FirstOrDefault(o => SpecPaths.Same(o.FullPath, path));

    internal SpecFileOption FindOrAdd(string path)
    {
        if (Find(path) is { } option)
        {
            return option;
        }

        option = new SpecFileOption(path, Display(path));
        AvailableSpecs.Add(option);
        RebuildTree();
        return option;
    }

    // Relative to the spec folder when the file is inside it.
    internal string Display(string path) => SpecPaths.Display(path, SpecFolderPath);

    // Selects the open spec's row, expanding its folders, without reopening it.
    internal void SyncSelection()
    {
        var path = _host.SelectedSpecPath;
        var node = path is null ? null : SpecTree.SelectMany(n => n.SelfAndDescendants()).FirstOrDefault(n => n.IsFile && SpecPaths.Same(n.Path, path));
        for (var parent = node?.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }

        _syncing = true;
        try
        {
            SelectedSpecNode = node;
        }
        finally
        {
            _syncing = false;
        }
    }

    // ---------------------------------------------------------------- commands

    // "Choose Folder…": list every Markdown file under a folder, in all subfolders.
    [RelayCommand]
    private async Task ChooseSpecFolderAsync()
    {
        var folder = await _folderPickerService.PickFolderAsync();
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
        {
            await _host.SetSpecFolderAsync(SpecPaths.Same(folder, _workingDirectory) ? null : SpecPaths.Normalize(folder));
        }
    }

    // "Browse…" (R2.2): open any Markdown file. One discovery wouldn't find is remembered for
    // this working directory so it stays in the list.
    [RelayCommand]
    private async Task BrowseAsync()
    {
        var picked = await _filePickerService.PickFilesAsync(BrowseRequest);
        if (picked.Count == 0)
        {
            return;
        }

        var path = picked[0];
        if (!string.IsNullOrWhiteSpace(_workingDirectory)
            && Find(path) is null
            && !_state.ExtraSpecPaths.Any(p => SpecPaths.Same(p, path)))
        {
            _state.ExtraSpecPaths.Add(path);
            _host.SaveSettings();
        }

        await _host.OpenFileAsync(FindOrAdd(path));
    }

    [RelayCommand(CanExecute = nameof(HasCustomSpecFolder))]
    private Task UseWorkingDirectoryFolderAsync() => _host.SetSpecFolderAsync(null);

    [RelayCommand]
    private Task RefreshSpecFilesAsync() => RefreshAsync();

    // ---------------------------------------------------------------- tree

    partial void OnSpecFileFilterChanged(string value)
    {
        if (!_syncing)
        {
            RebuildTree();
        }
    }

    partial void OnSelectedSpecNodeChanged(SpecFileNodeViewModel? value)
    {
        // Folders only expand; picking a file opens it the same way the old picker did.
        if (!_syncing && value?.File is { } file)
        {
            _ = _host.OpenFileAsync(file);
        }
    }

    private void RebuildTree()
    {
        _syncing = true;
        try
        {
            var (nodes, shown) = SpecFileTreeBuilder.Build(AvailableSpecs, SpecFolderPath, SpecFileFilter, _collapsedFolders, OnFolderExpandedChanged);
            SpecTree.Clear();
            foreach (var node in nodes)
            {
                SpecTree.Add(node);
            }

            SpecFileCountText = !string.IsNullOrWhiteSpace(SpecFileFilter)
                ? string.Format("SpecTodo_SpecFileCountFiltered".Resolve(), shown, AvailableSpecs.Count)
                : AvailableSpecs.Count == 1 ? "SpecTodo_SpecFileCountOne".Resolve()
                : string.Format("SpecTodo_SpecFileCount".Resolve(), AvailableSpecs.Count);
        }
        finally
        {
            _syncing = false;
        }

        SyncSelection();
    }

    private void OnFolderExpandedChanged(SpecFileNodeViewModel node, bool expanded)
    {
        if (expanded)
        {
            _collapsedFolders.Remove(node.Path);
        }
        else
        {
            _collapsedFolders.Add(node.Path);
        }
    }
}
