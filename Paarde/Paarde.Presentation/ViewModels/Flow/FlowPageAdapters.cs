using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Paarde.Core.Contracts.Services;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Models;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels.Flow;

public interface IFlowPageAdapterFactory
{
    // Called once by the coordinator; hooks flow events that happen off-page (Review's apply).
    void Initialize(IFlowCoordinator coordinator);

    // The flow-step view of an existing page view model, or null for a tools page.
    IFlowStepPage? Create(object pageViewModel, IFlowCoordinator coordinator);
}

// Epic 35: wraps a page that predates the flow (the full ToDo editor, opened by the Spec step's
// Edit spec) so it gets a footer primary without its constructor changing. The step pages
// (Project, Spec, Build, Test, Save) implement IFlowStepPage themselves.
public sealed class FlowPageAdapterFactory(IServiceProvider services) : IFlowPageAdapterFactory
{
    private readonly ConditionalWeakTable<object, IFlowStepPage> _adapters = new();

    public void Initialize(IFlowCoordinator coordinator)
    {
        // Applying on the Build step leaves the checks to the Test step. (BuildStepViewModel
        // hooks Applied itself; it can't be resolved here, inside the coordinator's constructor.)
        if (services.GetService<TutorialViewModel>() is { } tutorial)
        {
            tutorial.DeferPostApplyChecksToFlow = true;
        }
    }

    public IFlowStepPage? Create(object pageViewModel, IFlowCoordinator coordinator)
    {
        if (_adapters.TryGetValue(pageViewModel, out var existing))
        {
            return existing;
        }

        IFlowStepPage? adapter = pageViewModel switch
        {
            SpecTodoViewModel spec => new SpecEditorFlowPage(spec, coordinator),
            _ => null,
        };

        if (adapter != null)
        {
            _adapters.AddOrUpdate(pageViewModel, adapter);
        }

        return adapter;
    }
}

public abstract partial class FlowPageAdapter : ObservableObject, IFlowStepPage
{
    protected FlowPageAdapter(IFlowCoordinator coordinator)
    {
        Coordinator = coordinator;
        coordinator.StateChanged += (_, _) => Refresh();
        coordinator.PropertyChanged += (_, _) => Refresh();
    }

    protected IFlowCoordinator Coordinator { get; }

    public abstract FlowStep FlowStep { get; }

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
    private string? flowBackLabel;

    [ObservableProperty]
    private ICommand? flowBackCommand;

    public abstract void Refresh();

    protected void SetPrimary(string label, ICommand? command, bool navigationOnly, string? status)
    {
        FlowPrimaryLabel = label;
        FlowPrimaryCommand = command;
        FlowPrimaryIsNavigationOnly = navigationOnly;
        FlowStatus = status;
    }

    protected ICommand Navigate(FlowStep step) => new RelayCommand(() => Coordinator.GoTo(step, FlowEntryReason.Next));
}

// The full ToDo editor inside the Spec step (Spec step → Edit spec). Its big button saves, then
// goes back to the plain checklist.
public sealed class SpecEditorFlowPage : FlowPageAdapter
{
    private readonly SpecTodoViewModel _spec;
    private readonly ICommand _done;
    private readonly ICommand _back;

    public SpecEditorFlowPage(SpecTodoViewModel spec, IFlowCoordinator coordinator)
        : base(coordinator)
    {
        _spec = spec;
        _back = new RelayCommand(() => Coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back));
        _done = new AsyncRelayCommand(SaveAndReturnAsync);
        spec.PropertyChanged += OnSpecPropertyChanged;
        FlowBackLabel = "← Back to the checklist";
        FlowBackCommand = _back;
        Refresh();
    }

    public override FlowStep FlowStep => FlowStep.Spec;

    public override void Refresh()
    {
        if (_spec.HasPendingChanges)
        {
            SetPrimary("Save and go back", _done, false, "Saves the spec, then shows the checklist again.");
            FlowInstruction = "Edit the spec.";
            FlowHelp = "Add, change or tick off items. Save when you're done.";
        }
        else
        {
            SetPrimary("Done editing →", _back, true, "Back to the checklist.");
            FlowInstruction = "Edit the spec.";
            FlowHelp = "Add, change or tick off items. Click Done editing when it looks right.";
        }
    }

    private async Task SaveAndReturnAsync()
    {
        if (_spec.SaveCommand is IAsyncRelayCommand save)
        {
            await save.ExecuteAsync(null);
        }
        else
        {
            _spec.SaveCommand.Execute(null);
        }

        if (!_spec.HasPendingChanges)
        {
            Coordinator.GoTo(FlowStep.Spec, FlowEntryReason.Back);
        }
    }

    private void OnSpecPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecTodoViewModel.HasPendingChanges))
        {
            Refresh();
        }
    }
}
