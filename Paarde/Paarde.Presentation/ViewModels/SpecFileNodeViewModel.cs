using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels;

// One row of the Spec ToDo page's spec-file tree: a folder, or a Markdown file (File is set).
public sealed partial class SpecFileNodeViewModel : ObservableObject
{
    private readonly Action<SpecFileNodeViewModel, bool>? _expandedChanged;
    private bool _silent;

    [ObservableProperty]
    private bool isExpanded;

    private SpecFileNodeViewModel(string name, string path, SpecFileOption? file, SpecFileNodeViewModel? parent, Action<SpecFileNodeViewModel, bool>? expandedChanged)
    {
        Name = name;
        Path = path;
        File = file;
        Parent = parent;
        _expandedChanged = expandedChanged;
    }

    public string Name { get; }

    // The folder's path relative to the spec folder ("specs/demo"), or the file's full path.
    public string Path { get; }

    public SpecFileOption? File { get; }

    public SpecFileNodeViewModel? Parent { get; }

    public bool IsFolder => File is null;

    public bool IsFile => File is not null;

    public string ToolTip => File?.FullPath ?? Path;

    public ObservableCollection<SpecFileNodeViewModel> Children { get; } = new();

    public static SpecFileNodeViewModel ForFolder(string name, string path, SpecFileNodeViewModel? parent, Action<SpecFileNodeViewModel, bool> expandedChanged) =>
        new(name, path, null, parent, expandedChanged);

    public static SpecFileNodeViewModel ForFile(SpecFileOption file, string name, SpecFileNodeViewModel? parent) =>
        new(name, file.FullPath, file, parent, null);

    public IEnumerable<SpecFileNodeViewModel> SelfAndDescendants()
    {
        yield return this;
        foreach (var descendant in Children.SelectMany(c => c.SelfAndDescendants()))
        {
            yield return descendant;
        }
    }

    public void SetExpandedSilently(bool value)
    {
        _silent = true;
        try
        {
            IsExpanded = value;
        }
        finally
        {
            _silent = false;
        }
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (!_silent)
        {
            _expandedChanged?.Invoke(this, value);
        }
    }

    public override string ToString() => Name;
}
