using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Paarde.Core.SpecTodo;

namespace Paarde.Presentation.ViewModels;

public enum SpecTodoEditorMode
{
    AddSibling,
    AddChild,
    Edit,
}

// The Spec ToDo page's inline add/edit panel (R5.7). Inline rather than a dialog because
// IDialogService has no input dialog, and an inline panel needs no new per-front-end contract.
public partial class SpecTodoItemEditorViewModel : ObservableObject
{
    private readonly Func<SpecTodoItemEditorViewModel, bool> _commit;
    private readonly Action _cancel;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private string title;

    [ObservableProperty]
    private SpecItemKind kind;

    [ObservableProperty]
    private bool asHeading;

    public SpecTodoItemEditorViewModel(
        SpecTodoEditorMode mode,
        string title,
        SpecItemKind kind,
        bool asHeading,
        bool canChooseHeading,
        Func<SpecTodoItemEditorViewModel, bool> commit,
        Action cancel)
    {
        Mode = mode;
        this.title = title;
        this.kind = kind;
        this.asHeading = asHeading;
        CanChooseHeading = canChooseHeading;
        _commit = commit;
        _cancel = cancel;
    }

    public SpecTodoEditorMode Mode { get; }

    public string Heading => Mode switch
    {
        SpecTodoEditorMode.AddSibling => "Add item",
        SpecTodoEditorMode.AddChild => "Add child",
        _ => "Edit item",
    };

    public string CommitText => Mode == SpecTodoEditorMode.Edit ? "Save" : "Add";

    public IReadOnlyList<SpecItemKind> AvailableKinds { get; } = Enum.GetValues<SpecItemKind>();

    // Only under a heading may the user choose sub-heading vs task-list line (R5.2).
    public bool CanChooseHeading { get; }

    // Two-way radio-button helper: the inverse of AsHeading.
    public bool AsTaskListLine
    {
        get => !AsHeading;
        set => AsHeading = !value;
    }

    partial void OnAsHeadingChanged(bool value) => OnPropertyChanged(nameof(AsTaskListLine));

    private bool CanCommit() => !string.IsNullOrWhiteSpace(Title);

    [RelayCommand(CanExecute = nameof(CanCommit))]
    private void Commit()
    {
        if (CanCommit())
        {
            _commit(this);
        }
    }

    [RelayCommand]
    private void Cancel() => _cancel();
}
