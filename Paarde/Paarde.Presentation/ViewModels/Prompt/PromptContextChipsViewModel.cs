using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Models;

namespace Paarde.Presentation.ViewModels.Prompt;

// specs/code-mode T12 (R5.2), design §4. The Code session's context chips: the focused editor's file
// and selection, plus the task chip (T21). A removed chip stays removed until what it describes
// changes (another file, another selection), so removing it means "not this one".
public sealed partial class PromptContextChipsViewModel : ObservableObject
{
    private readonly IActiveEditorContext _editor;
    private readonly IWorkingDirectoryContext _workingDirectory;
    private readonly HashSet<PromptContextChip> _removed = [];
    private PromptContextChip? _task;

    public ObservableCollection<PromptContextChip> Chips { get; } = [];

    public bool HasChips => Chips.Count > 0;

    public PromptContextChipsViewModel(IActiveEditorContext editor, IWorkingDirectoryContext workingDirectory)
    {
        _editor = editor;
        _workingDirectory = workingDirectory;
        _editor.DocumentChanged += (_, _) => Refresh();
        _editor.SelectionChanged += Refresh;
        Chips.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasChips));
        Refresh();
    }

    // The prompt text as the agent gets it: the chips that are showing, then what the user typed.
    public string Decorate(string prompt) => CodePromptBuilder.Compose(prompt, Chips);

    // T21 (R9.5): the task being edited by hand, or null when none is.
    public void SetTask(PromptContextChip? task)
    {
        _task = task;
        Refresh();
    }

    [RelayCommand]
    private void Remove(PromptContextChip chip)
    {
        _removed.Add(chip);
        Chips.Remove(chip);
    }

    private void Refresh()
    {
        var current = CodePromptBuilder.ChipsFor(_editor.FilePath, _editor.Selection, _workingDirectory.CurrentPath).ToList();
        if (_task is not null)
        {
            current.Insert(0, _task);
        }

        // Forget removals of chips that no longer apply, so the same file opened again later shows.
        _removed.IntersectWith(current);
        var showing = current.Where(c => !_removed.Contains(c)).ToList();
        if (showing.SequenceEqual(Chips))
        {
            return;
        }

        Chips.Clear();
        foreach (var chip in showing)
        {
            Chips.Add(chip);
        }
    }
}
