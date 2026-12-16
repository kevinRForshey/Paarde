using Paarde.Core.Flow;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Presentation.ViewModels.Workbench;

public sealed record ToolPageOpenedEventArgs(ToolPageDocument Document, object? Parameter);

// specs/passenger-style-shell R6.1/R6.2: the centre tab strip. Documents[0] is always the step tab;
// tools pages open once each (opening one again selects it), and closing a tab selects its left
// neighbour. Views are kept alive by the front end, so switching tabs loses nothing (R3.5, AC-2).
public sealed partial class WorkbenchDocumentsViewModel : ObservableObject, IWorkbenchDocuments
{
    private readonly IFlowCoordinator _coordinator;
    private readonly ILogger<WorkbenchDocumentsViewModel> _logger;

    // files is the open files (T21); without it, files open on the Explorer page as before.
    public WorkbenchDocumentsViewModel(IFlowCoordinator coordinator, OpenFilesViewModel? files = null, ILogger<WorkbenchDocumentsViewModel>? logger = null)
    {
        _coordinator = coordinator;
        _logger = logger ?? NullLogger<WorkbenchDocumentsViewModel>.Instance;
        Step = new StepDocument(coordinator);
        Documents.Add(Step);
        selected = Step;
        _recent.Add(Step);

        Files = files;
        if (files is not null)
        {
            AttachFiles(files);
        }
    }

    public StepDocument Step { get; }

    public ObservableCollection<WorkbenchDocument> Documents { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepSelected))]
    private WorkbenchDocument selected;

    public bool IsStepSelected => ReferenceEquals(Selected, Step);

    // Raised on every OpenToolPage, new tab or not, so the host can pass the parameter to the
    // page's OnNavigatedTo (once the view exists).
    public event EventHandler<ToolPageOpenedEventArgs>? ToolPageOpened;

    // Raised after a tab is closed, so the host can drop its view and tell the page it was left.
    public event EventHandler<WorkbenchDocument>? DocumentClosed;

    // R5.3: a spec file chosen in the Specs tool window opens the Spec step's task editor in the
    // step tab, which comes forward even when the flow was already there.
    public void ShowSpecTaskEditor()
    {
        _coordinator.GoToPage(typeof(SpecTodoViewModel).FullName!, FlowStep.Spec, FlowEntryReason.User);
        SelectStep();
    }

    public void OpenToolPage(Type pageViewModel, object? parameter = null)
    {
        if (TryOpenFileFor(pageViewModel, parameter))
        {
            return;
        }

        var existing = Documents.OfType<ToolPageDocument>().FirstOrDefault(d => d.PageViewModel == pageViewModel);
        if (existing is null)
        {
            var (title, glyph) = Describe(pageViewModel);
            existing = new ToolPageDocument(pageViewModel, title, glyph);
            Documents.Add(existing);
        }

        Selected = existing;
        ToolPageOpened?.Invoke(this, new ToolPageOpenedEventArgs(existing, parameter));
    }

    // Pages that open as tabs when something navigates to them (R6.2). The step pages, and the
    // task editor the Spec step opens through the flow (FlowCoordinator.GoToPage), stay in the
    // step tab's frame.
    public static bool IsToolPage(Type pageViewModel) =>
        pageViewModel == typeof(SettingsViewModel)
        || pageViewModel == typeof(HistoryViewModel)
        || pageViewModel == typeof(TerminalViewModel)
        || pageViewModel == typeof(ExplorerViewModel);

    public void SelectStep() => Selected = Step;

    // The selected tab can't be null: anything that would clear it goes back to the step tab.
    partial void OnSelectedChanged(WorkbenchDocument value)
    {
        if (value is null)
        {
            Selected = Step;
            return;
        }

        OnSelectedForFiles(value);
    }

    [RelayCommand]
    private void Close(WorkbenchDocument? document)
    {
        if (document is null || !document.CanClose)
        {
            return;
        }

        if (document is FileDocument file && Files is not null)
        {
            CloseFile(file);
            return;
        }

        var index = Documents.IndexOf(document);
        if (index < 0)
        {
            return;
        }

        var wasSelected = ReferenceEquals(Selected, document);
        Documents.RemoveAt(index);
        if (wasSelected)
        {
            Selected = Documents[index - 1];
        }

        DocumentClosed?.Invoke(this, document);
    }

    // Tab title and glyph for the tools pages the shell knows; anything else is named after its
    // type without the "ViewModel" suffix.
    public static (string Title, string Glyph) Describe(Type pageViewModel) => pageViewModel.Name switch
    {
        nameof(SettingsViewModel) => ("Settings", NavIcons.Settings),
        nameof(HistoryViewModel) => ("History", NavIcons.History),
        nameof(TerminalViewModel) => ("Terminal", NavIcons.Terminal),
        nameof(ExplorerViewModel) => ("Explorer", NavIcons.Explorer),
        nameof(SpecTodoViewModel) => ("Task editor", NavIcons.ToDo),
        nameof(PromptViewModel) => ("Prompt", NavIcons.Compose),
        nameof(TutorialViewModel) => ("Review", NavIcons.Review),
        _ => (pageViewModel.Name.Replace("ViewModel", string.Empty), NavIcons.Home),
    };
}
