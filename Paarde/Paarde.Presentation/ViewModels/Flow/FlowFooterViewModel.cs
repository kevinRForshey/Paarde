using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// Epic 35 R2.3: the footer under every flow page: Back on the left, the page's one primary
// ("next") button on the right, and a status line between them.
public sealed partial class FlowFooterViewModel : ObservableObject
{
    private readonly IFlowCoordinator _coordinator;
    private readonly RelayCommand _defaultBack;
    private IFlowStepPage? _page;

    [ObservableProperty]
    private bool isVisible;

    [ObservableProperty]
    private string primaryLabel = string.Empty;

    [ObservableProperty]
    private ICommand? primaryCommand;

    [ObservableProperty]
    private bool hasPrimary;

    [ObservableProperty]
    private string? status;

    [ObservableProperty]
    private string backLabel = string.Empty;

    [ObservableProperty]
    private ICommand? backCommand;

    [ObservableProperty]
    private bool hasBack;

    [ObservableProperty]
    private string stepText = string.Empty;

    public FlowFooterViewModel(IFlowCoordinator coordinator)
    {
        _coordinator = coordinator;
        _defaultBack = new RelayCommand(() => _coordinator.GoBack());
        coordinator.PropertyChanged += OnCoordinatorPropertyChanged;
        coordinator.StateChanged += (_, _) => Refresh();
        AttachPage(coordinator.ActivePage);
    }

    // Flow: Next Step (Ctrl+Alt+Right). Only fires a primary that just navigates, so a shortcut can
    // never apply, commit or push by accident (R2.4).
    [RelayCommand]
    private void NextStep()
    {
        if (_page is { FlowPrimaryIsNavigationOnly: true, FlowPrimaryCommand: { } command } && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    // Flow: Previous Step (Ctrl+Alt+Left).
    [RelayCommand]
    private void PreviousStep()
    {
        if (BackCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private void OnCoordinatorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IFlowCoordinator.ActivePage))
        {
            AttachPage(_coordinator.ActivePage);
        }
    }

    private void AttachPage(IFlowStepPage? page)
    {
        if (ReferenceEquals(page, _page))
        {
            Refresh();
            return;
        }

        if (_page != null)
        {
            _page.PropertyChanged -= OnPagePropertyChanged;
        }

        _page = page;
        if (_page != null)
        {
            _page.PropertyChanged += OnPagePropertyChanged;
        }

        Refresh();
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        IsVisible = _page != null;
        if (_page is null)
        {
            return;
        }

        PrimaryLabel = _page.FlowPrimaryLabel;
        PrimaryCommand = _page.FlowPrimaryCommand;
        HasPrimary = !string.IsNullOrEmpty(_page.FlowPrimaryLabel);
        Status = _page.FlowStatus;
        StepText = _coordinator.CurrentStep == FlowStep.Done
            ? "Flow complete"
            : $"Step {(int)_page.FlowStep + 1} of 5 · {FlowCoordinator.DisplayName(_page.FlowStep)}";

        if (_page.FlowBackLabel != null)
        {
            BackLabel = _page.FlowBackLabel;
            BackCommand = _page.FlowBackCommand;
        }
        else if (_page.FlowStep > FlowStep.Folder)
        {
            BackLabel = $"← Back: {FlowCoordinator.DisplayName(_page.FlowStep - 1)}";
            BackCommand = _defaultBack;
        }
        else
        {
            BackLabel = string.Empty;
            BackCommand = null;
        }

        HasBack = BackCommand != null;
    }
}
