using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;

namespace Paarde.Presentation.ViewModels.Workbench;

// specs/passenger-style-shell R6.1/R6.2: the centre tab strip. Documents[0] is always the step tab;
// tools pages open once each (opening one again selects it), and closing a tab selects its left
// neighbour. Views are kept alive by the front end, so switching tabs loses nothing (R3.5, AC-2).
public sealed partial class WorkbenchDocumentsViewModel : ObservableObject, IWorkbenchDocuments
{
    public WorkbenchDocumentsViewModel(IFlowCoordinator coordinator)
    {
        Step = new StepDocument(coordinator);
        Documents.Add(Step);
        selected = Step;
    }

    public StepDocument Step { get; }

    public ObservableCollection<WorkbenchDocument> Documents { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepSelected))]
    private WorkbenchDocument selected;

    public bool IsStepSelected => ReferenceEquals(Selected, Step);

    public void OpenToolPage(Type pageViewModel)
    {
        var existing = Documents.OfType<ToolPageDocument>().FirstOrDefault(d => d.PageViewModel == pageViewModel);
        if (existing is null)
        {
            var (title, glyph) = Describe(pageViewModel);
            existing = new ToolPageDocument(pageViewModel, title, glyph);
            Documents.Add(existing);
        }

        Selected = existing;
    }

    public void SelectStep() => Selected = Step;

    // The selected tab can't be null: anything that would clear it goes back to the step tab.
    partial void OnSelectedChanged(WorkbenchDocument value)
    {
        if (value is null)
        {
            Selected = Step;
        }
    }

    [RelayCommand]
    private void Close(WorkbenchDocument? document)
    {
        if (document is null || !document.CanClose)
        {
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
