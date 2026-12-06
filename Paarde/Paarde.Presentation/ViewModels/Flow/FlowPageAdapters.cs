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

// Epic 35: wraps the pages that predate the flow (Home, ToDo, Compose, Review) so each gets a
// footer primary without its constructor changing. New pages (Test, Git) implement
// IFlowStepPage themselves.
public sealed class FlowPageAdapterFactory(IServiceProvider services) : IFlowPageAdapterFactory
{
    private readonly ConditionalWeakTable<object, IFlowStepPage> _adapters = new();

    public void Initialize(IFlowCoordinator coordinator)
    {
        var tutorial = services.GetService<TutorialViewModel>();
        if (tutorial != null)
        {
            _adapters.Add(tutorial, new ReviewFlowPage(tutorial, services.GetRequiredService<IPromptResultStore>(), coordinator));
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
            MainViewModel => new HomeFlowPage(services.GetRequiredService<PromptViewModel>(), coordinator),
            SpecTodoViewModel spec => new SpecFlowPage(spec, services.GetRequiredService<PromptViewModel>(), coordinator),
            PromptViewModel prompt => new ComposeFlowPage(prompt, services.GetRequiredService<IPromptResultStore>(), coordinator),
            TutorialViewModel tutorial => new ReviewFlowPage(tutorial, services.GetRequiredService<IPromptResultStore>(), coordinator),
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
    private IReadOnlyList<FlowSubStep>? flowSubSteps;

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

// R3: Home is the Folder step.
public sealed class HomeFlowPage : FlowPageAdapter
{
    private readonly PromptViewModel _prompt;
    private readonly ICommand _openFolder;
    private readonly ICommand _next;

    public HomeFlowPage(PromptViewModel prompt, IFlowCoordinator coordinator)
        : base(coordinator)
    {
        _prompt = prompt;
        _openFolder = new AsyncRelayCommand(OpenFolderAsync);
        _next = Navigate(FlowStep.Spec);
        Refresh();
    }

    public override FlowStep FlowStep => FlowStep.Folder;

    public override void Refresh()
    {
        var folder = Coordinator.WorkingDirectoryPath;
        if (string.IsNullOrWhiteSpace(folder))
        {
            SetPrimary("Open a folder…", _openFolder, false, "Start by opening the folder you want to work in.");
            FlowInstruction = "Click Open a folder… and choose the project you want to work on.";
        }
        else
        {
            SetPrimary("Next: Choose a spec →", _next, true, $"Folder: {folder}");
            FlowInstruction = "Your project folder is open. Continue to choose a spec, or change the folder.";
        }

        FlowBackLabel = "Change folder…";
        FlowBackCommand = string.IsNullOrWhiteSpace(folder) ? null : _openFolder;
    }

    private async Task OpenFolderAsync()
    {
        var before = Coordinator.WorkingDirectoryPath;
        await _prompt.BrowseWorkingDirectoryCommand.ExecuteAsync(null);
        if (!string.IsNullOrWhiteSpace(_prompt.WorkingDirectoryPath) && _prompt.WorkingDirectoryPath != before)
        {
            await Coordinator.AutoAdvanceAsync(FlowStep.Spec, FlowEntryReason.Next, "Flow_AutoAdvancedToSpec".Resolve());
        }
    }
}

// R4: the Spec step, on today's ToDo page.
public sealed class SpecFlowPage : FlowPageAdapter
{
    private readonly SpecTodoViewModel _spec;
    private readonly PromptViewModel _prompt;
    private readonly ICommand _implement;
    private readonly ICommand _skip;
    private readonly ICommand _test;

    public SpecFlowPage(SpecTodoViewModel spec, PromptViewModel prompt, IFlowCoordinator coordinator)
        : base(coordinator)
    {
        _spec = spec;
        _prompt = prompt;
        _implement = new RelayCommand(ImplementOpenItems);
        _skip = Navigate(FlowStep.Implement);
        _test = Navigate(FlowStep.Test);
        spec.PropertyChanged += OnSpecPropertyChanged;
        Refresh();
    }

    public override FlowStep FlowStep => FlowStep.Spec;

    public override void Refresh()
    {
        if (_spec.HasPendingChanges)
        {
            SetPrimary("Save spec", _spec.SaveCommand, false, "Save your edits before implementing them.");
            FlowInstruction = "You have unsaved edits. Save the spec before implementing it.";
            return;
        }

        var rework = Coordinator.LastEntryReason == FlowEntryReason.Rework && Coordinator.CurrentStep == FlowStep.Spec;
        if (!_spec.IsLoaded)
        {
            SetPrimary("Skip to Implement →", _skip, true, "Pick a spec from the list, or skip ahead and describe the work yourself.");
            FlowInstruction = "Pick a spec from the list. Or skip ahead and describe the work yourself in the next step.";
            return;
        }

        var open = _spec.GetOpenItemTitles().Count;
        var progress = $"{_spec.DoneCount} of {_spec.TotalCount} done";
        if (open > 0)
        {
            SetPrimary($"Next: Implement {open} open item{(open == 1 ? "" : "s")} →", _implement, true,
                rework ? $"Rework: change the spec, then implement it again. {progress}." : $"{_spec.OpenSpecDisplayName}: {progress}.");
            FlowInstruction = rework
                ? "Change the spec based on what you found in testing, save it, then implement it again."
                : $"Review the {open} open item{(open == 1 ? "" : "s")} below and edit the spec if needed. Then click Implement to hand them to the agent.";
        }
        else
        {
            SetPrimary("Next: Test →", _test, true, $"{_spec.OpenSpecDisplayName}: every item is done.");
            FlowInstruction = "Every item in this spec is done. Continue to test the changes.";
        }
    }

    private void ImplementOpenItems()
    {
        var prompt = FlowPrompts.Implement(_spec.OpenSpecPath, Coordinator.WorkingDirectoryPath, _spec.GetOpenItemTitles());
        _prompt.LoadLaunchRequest(new PromptLaunchRequest(prompt, Coordinator.WorkingDirectoryPath, AutoRun: false));
        Coordinator.GoTo(FlowStep.Implement, FlowEntryReason.Next);
    }

    private void OnSpecPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SpecTodoViewModel.HasPendingChanges) or nameof(SpecTodoViewModel.IsLoaded)
            or nameof(SpecTodoViewModel.DoneCount) or nameof(SpecTodoViewModel.TotalCount))
        {
            Refresh();
        }
    }
}

// The Implement step's Compose half.
public sealed class ComposeFlowPage : FlowPageAdapter
{
    private readonly PromptViewModel _prompt;
    private readonly IPromptResultStore _results;
    private readonly ICommand _review;
    private string _resultSeen;

    public ComposeFlowPage(PromptViewModel prompt, IPromptResultStore results, IFlowCoordinator coordinator)
        : base(coordinator)
    {
        _prompt = prompt;
        _results = results;
        _resultSeen = results.Files.Count > 0 ? string.Empty : results.Tutorial;
        _review = new RelayCommand(() =>
        {
            MarkResultSeen();
            Coordinator.GoToPage(typeof(TutorialViewModel).FullName!, FlowStep.Implement, FlowEntryReason.Next);
        });
        prompt.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(PromptViewModel.IsRunning) or nameof(PromptViewModel.PromptText) or nameof(PromptViewModel.StreamProgressDisplay))
            {
                Refresh();
            }
        };
        results.PropertyChanged += (_, _) => Refresh();
        prompt.RunPromptCommand.CanExecuteChanged += (_, _) => Refresh();
        Refresh();
    }

    public override FlowStep FlowStep => FlowStep.Implement;

    // A result the user hasn't reviewed yet (set by a finished run, cleared by a new run number).
    public bool HasFreshResult => _results.Tutorial != _resultSeen && (_results.Files.Count > 0 || _results.Tutorial.Length > 0);

    public void MarkResultSeen() => _resultSeen = _results.Tutorial;

    public override void Refresh()
    {
        if (_prompt.IsRunning)
        {
            SetPrimary("Agent is running…", null, false, string.IsNullOrEmpty(_prompt.StreamProgressDisplay) ? "Waiting for the agent." : _prompt.StreamProgressDisplay);
            FlowInstruction = "The agent is working. Its explanation appears under Agent output as it goes. Review opens when it finishes.";
            FlowSubSteps = FlowGuidance.ImplementSubSteps(1);
            return;
        }

        if (HasFreshResult)
        {
            var count = _results.Files.Count;
            SetPrimary(count > 0 ? $"Next: Review {count} change{(count == 1 ? "" : "s")} →" : "Next: Review the answer →", _review, true,
                $"Run {Coordinator.RunNumber} finished.");
            FlowInstruction = "The agent finished. Continue to review what it proposed.";
            FlowSubSteps = FlowGuidance.ImplementSubSteps(2);
            return;
        }

        var empty = string.IsNullOrWhiteSpace(_prompt.PromptText);
        SetPrimary("Run agent", _prompt.RunPromptCommand, false,
            empty
                ? "Describe what to build, or use the Spec step's Implement button to fill this in."
                : $"Run {Coordinator.RunNumber}: run the agent, then review its changes.");
        FlowInstruction = empty
            ? "Type what you want built in the box below (or go back to Spec and click Implement to fill it in)."
            : "Check the request below, then click Run agent.";
        FlowSubSteps = FlowGuidance.ImplementSubSteps(empty ? 0 : 1);
    }
}

// The Implement step's Review half. Applying completes Implement and (with Auto-advance) moves to Test.
public sealed class ReviewFlowPage : FlowPageAdapter
{
    private readonly TutorialViewModel _tutorial;
    private readonly IPromptResultStore _results;
    private readonly ICommand _test;
    private bool _applied;

    public ReviewFlowPage(TutorialViewModel tutorial, IPromptResultStore results, IFlowCoordinator coordinator)
        : base(coordinator)
    {
        _tutorial = tutorial;
        _results = results;
        _test = Navigate(FlowStep.Test);
        tutorial.DeferPostApplyChecksToFlow = true;
        tutorial.Applied += OnApplied;
        tutorial.Files.CollectionChanged += OnFilesChanged;
        results.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IPromptResultStore.Tutorial))
            {
                _applied = false;
                Refresh();
            }
        };
        FlowBackLabel = "← Back to Compose";
        FlowBackCommand = new RelayCommand(() => Coordinator.GoToPage(typeof(PromptViewModel).FullName!, FlowStep.Implement, FlowEntryReason.Back));
        Refresh();
    }

    public override FlowStep FlowStep => FlowStep.Implement;

    public override void Refresh()
    {
        if (_applied || _tutorial.Files.Count == 0)
        {
            SetPrimary("Next: Test the changes →", _test, true,
                _applied ? $"Run {Coordinator.RunNumber} applied." : "No file changes to apply.");
            FlowInstruction = _applied
                ? "The changes are on disk. Continue to test them."
                : "The agent didn't propose any file changes. Read its answer, then continue, or go back to Compose to ask again.";
            FlowSubSteps = FlowGuidance.ImplementSubSteps(3);
            return;
        }

        SetPrimary("Apply selected changes", _tutorial.ApplySelectedCommand, false,
            $"{_tutorial.Files.Count} file(s) proposed. Apply the ones you want, then test them.");
        FlowInstruction = "Read each proposed change. Untick any you don't want, then click Apply selected changes.";
        FlowSubSteps = FlowGuidance.ImplementSubSteps(2);
    }

    private async void OnApplied(object? sender, EventArgs e)
    {
        _applied = true;
        Coordinator.CompleteStep(FlowStep.Implement);
        Refresh();
        try
        {
            await Coordinator.AutoAdvanceAsync(FlowStep.Test, FlowEntryReason.AfterApply, "Flow_AutoAdvancedToTest".Resolve());
        }
        catch (Exception)
        {
            // Auto-advance is a convenience; the footer's Next: Test still works.
        }
    }

    private void OnFilesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();
}
