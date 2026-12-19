using Paarde.Core.Flow;
using Paarde.Core.Models;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Icons;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Paarde.Presentation.ViewModels.Workbench;

public sealed record ToolPageOpenedEventArgs(ToolPageDocument Document, object? Parameter);

// specs/tool-window-shell R6.1/R6.2: the centre tab strip. Documents[0] is always the step tab;
// tools pages open once each (opening one again selects it), and closing a tab selects its left
// neighbour. Views are kept alive by the front end, so switching tabs loses nothing (R3.5, AC-2).
public sealed partial class WorkbenchDocumentsViewModel : ObservableObject, IWorkbenchDocuments
{
    private readonly IFlowCoordinator _coordinator;
    private readonly ILogger<WorkbenchDocumentsViewModel> _logger;

    // files is the open files (T21); without it, files open on the Explorer page as before.
    public WorkbenchDocumentsViewModel(IFlowCoordinator coordinator, OpenFilesViewModel? files = null, ILogger<WorkbenchDocumentsViewModel>? logger = null,
        IWorkModeService? workMode = null)
    {
        _coordinator = coordinator;
        _workMode = workMode;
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

        // specs/code-mode T8: the tab strip shows VisibleDocuments, which follows the mode.
        Documents.CollectionChanged += (_, _) => RefreshVisible();
        if (workMode is not null)
        {
            workMode.ModeChanged += (_, _) => OnModeChanged();
        }

        RefreshVisible();
        if (IsCodeMode)
        {
            Selected = CodeFallback();
        }
    }

    private readonly IWorkModeService? _workMode;

    private bool IsCodeMode => _workMode?.IsCode == true;

    // specs/code-mode T8 (R4.5): the start page Code mode shows with no other tab open.
    public CodeStartDocument CodeStart { get; } = new();

    // R3.2, R4.2: the tabs the strip shows. In Code mode the step tab is left out, not closed, so
    // the flow and its views survive; with nothing else open the start page takes its place.
    public ObservableCollection<WorkbenchDocument> VisibleDocuments { get; } = [];

    // R6.4: after a switch, the view moves keyboard focus to this document.
    public event EventHandler<WorkbenchDocument>? FocusRequested;

    private void RefreshVisible()
    {
        List<WorkbenchDocument> visible = IsCodeMode
            ? Documents.Where(d => d is not StepDocument).ToList()
            : [.. Documents];
        if (IsCodeMode && visible.Count == 0)
        {
            visible.Add(CodeStart);
        }

        if (visible.SequenceEqual(VisibleDocuments))
        {
            return;
        }

        VisibleDocuments.Clear();
        foreach (var document in visible)
        {
            VisibleDocuments.Add(document);
        }

        // The start page goes once a tab opens. (Anything else that leaves the strip moves the
        // selection itself, as before.)
        if (Selected is CodeStartDocument && !VisibleDocuments.Contains(CodeStart))
        {
            Selected = CodeFallback();
        }
    }

    private void OnModeChanged()
    {
        RefreshVisible();
        if (IsCodeMode && Selected is StepDocument)
        {
            Selected = CodeFallback();
        }
        else if (!IsCodeMode && Selected is CodeStartDocument)
        {
            Selected = Step;
        }

        FocusRequested?.Invoke(this, Selected);
    }

    // The most recent other tab, else the start page.
    private WorkbenchDocument CodeFallback() =>
        _recent.FirstOrDefault(d => d is not StepDocument and not CodeStartDocument && Documents.Contains(d))
        ?? Documents.FirstOrDefault(d => d is not StepDocument)
        ?? CodeStart;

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
        // specs/code-mode T8: a spec file chosen in Code mode goes back to Spec mode to show it.
        _workMode?.Set(WorkMode.Spec);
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

    // specs/code-mode T8: in Code mode the step tab is hidden, and the flow moving on its own (a
    // frame navigation) mustn't pull it forward. ShowStep is for the user asking for a step.
    public void SelectStep()
    {
        if (!IsCodeMode)
        {
            Selected = Step;
        }
    }

    // A step the user asked for (Back to a step, a spec file): Spec mode first, then the step tab.
    public void ShowStep()
    {
        _workMode?.Set(WorkMode.Spec);
        Selected = Step;
    }

    // The selected tab can't be null: anything that would clear it goes back to the step tab (in
    // Code mode, the most recent other tab or the start page).
    partial void OnSelectedChanged(WorkbenchDocument value)
    {
        if (value is null || (IsCodeMode && value is StepDocument))
        {
            Selected = IsCodeMode ? CodeFallback() : Step;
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
