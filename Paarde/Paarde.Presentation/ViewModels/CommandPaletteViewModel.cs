using System.Collections.ObjectModel;

using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Paarde.Presentation.ViewModels;

// A named, filterable command. CanExecute/Execute are plain delegates rather than
// ICommand so Build/Run/Stop (delegating to RunPanelViewModel's existing IAsyncRelayCommand/
// IRelayCommand) and "Go to <Page>" (a plain NavigateTo call) can share one shape without either
// kind needing a CommandParameter.
public sealed record PaletteCommand(string Name, Func<bool> CanExecute, Action Execute)
{
    // A snapshot taken when this entry is added to Results, not a live binding - the same
    // "re-evaluated on refresh, not pushed" shape every other list in this app already uses, so
    // the command palette's disabled state doesn't need its own change-notification plumbing.
    public bool IsEnabled => CanExecute();
}

// A DI singleton (ShellViewModel property, same shape as QuickOpenViewModel) so
// Ctrl+Shift+P reaches the same instance regardless of which page is currently navigated to. The
// registry is a hand-written list, not a reflection-based scan of every [RelayCommand] in the app
// - see requirements.md's non-goals.
public partial class CommandPaletteViewModel : ObservableObject
{
    private readonly IReadOnlyList<PaletteCommand> _registry;

    // Set once by ShellViewModel after both singletons exist - see
    // QuickOpenViewModel's matching field for why this isn't constructor injection.
    private QuickOpenViewModel? _quickOpenViewModel;

    [ObservableProperty]
    private bool isOpen;

    [ObservableProperty]
    private string query = string.Empty;

    [ObservableProperty]
    private PaletteCommand? selectedResult;

    public ObservableCollection<PaletteCommand> Results { get; } = new();

    // Entries whose name follows the app's state, built again each time the list is filtered.
    private readonly List<Func<PaletteCommand?>> _live = []; // null: not listed right now

    public CommandPaletteViewModel(RunPanelViewModel runPanelViewModel, SpecTodoViewModel specTodoViewModel, INavigationService navigationService,
        Flow.FlowGuideViewModel? flowGuide = null, IWorkModeService? workMode = null, AssistantPanelViewModel? agentPanel = null,
        ManualTaskService? manualTask = null)
    {
        PaletteCommand GoTo(string name, Type viewModelType) =>
            new($"Go to {name}", () => true, () => navigationService.NavigateTo(viewModelType.FullName!));

        _registry = new List<PaletteCommand>
        {
            new("Build", () => runPanelViewModel.BuildCommand.CanExecute(null), () => runPanelViewModel.BuildCommand.Execute(null)),
            new("Run", () => runPanelViewModel.RunCommand.CanExecute(null), () => runPanelViewModel.RunCommand.Execute(null)),
            new("Stop", () => runPanelViewModel.StopCommand.CanExecute(null), () => runPanelViewModel.StopCommand.Execute(null)),
            // T22: the Project tool window in the Avalonia shell, the Explorer page in WinUI.
            GoTo("Project", typeof(ExplorerViewModel)),
            GoTo("Terminal", typeof(TerminalViewModel)),
            GoTo("ToDo", typeof(SpecTodoViewModel)),
            new("ToDo: Save", () => specTodoViewModel.SaveCommand.CanExecute(null), () => specTodoViewModel.SaveCommand.Execute(null)),
            new("ToDo: Reload", () => specTodoViewModel.ReloadCommand.CanExecute(null), () => specTodoViewModel.ReloadCommand.Execute(null)),
            GoTo("History", typeof(HistoryViewModel)),
            GoTo("Settings", typeof(SettingsViewModel)),
        };

        // specs/tool-window-shell R5.6: the Tools ▾ menu that held Help is gone; the palette
        // (the toolbar's Search) is where it lives now.
        if (flowGuide is not null)
        {
            ((List<PaletteCommand>)_registry).Add(new("Help: How Paarde works",
                () => flowGuide.ShowHelpCommand.CanExecute(null), () => flowGuide.ShowHelpCommand.Execute(null)));
        }

        // specs/code-mode T10 (R1.4): one entry, titled for the mode it switches to.
        if (workMode is not null)
        {
            _live.Add(() => new(
                (workMode.IsCode ? "WorkMode_SwitchToSpec" : "WorkMode_SwitchToCode").Resolve(),
                () => true,
                () => workMode.Set(workMode.IsCode ? Core.Models.WorkMode.Spec : Core.Models.WorkMode.Code)));
        }

        // specs/code-mode T18 (R8.1): listed in Code mode, enabled once the chat has a prompt.
        if (manualTask is not null)
        {
            // specs/code-mode T21 (R9.1).
            _live.Add(() => manualTask.NextEditable() is not { } task ? null : new(
                string.Format("ManualTask_Palette".Resolve(), task.Id),
                () => true,
                () => _ = manualTask.EditByHandAsync(task.Id)));
        }

        if (agentPanel is not null)
        {
            _live.Add(() => !agentPanel.ShowTurnIntoSpec ? null : new("TurnIntoSpec_Palette".Resolve(),
                () => agentPanel.TurnIntoSpecCommand.CanExecute(null),
                () => agentPanel.TurnIntoSpecCommand.Execute(null)));
        }
    }

    public void AttachQuickOpen(QuickOpenViewModel quickOpenViewModel) => _quickOpenViewModel = quickOpenViewModel;

    [RelayCommand]
    private void Open()
    {
        _quickOpenViewModel?.CloseCommand.Execute(null);
        Query = string.Empty;
        Refilter(Query);
        IsOpen = true;
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    [RelayCommand]
    private void ExecuteSelected()
    {
        if (SelectedResult is { } selected && selected.CanExecute())
        {
            selected.Execute();
        }

        IsOpen = false;
    }

    partial void OnQueryChanged(string value) => Refilter(value);

    private void Refilter(string query)
    {
        Results.Clear();

        var all = _registry.Concat(_live.Select(entry => entry()).OfType<PaletteCommand>());
        var matches = string.IsNullOrWhiteSpace(query)
            ? all
            : all.Where(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        foreach (var match in matches)
        {
            Results.Add(match);
        }

        SelectedResult = Results.FirstOrDefault();
    }
}
