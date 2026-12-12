using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Flow;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Contracts.ViewModels;
using Paarde.Presentation.Services;

namespace Paarde.Presentation.ViewModels.Flow;

// Epic 35 R2.3: the footer under every flow page: Back on the left and the page's one big
// button on the right. PrimaryPulse is set when that button has just become "Continue →".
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

    // specs/ease-of-use R9.4: a primary with no command is shown disabled, not as a button that
    // looks clickable and does nothing.
    [ObservableProperty]
    private bool isPrimaryEnabled;

    [ObservableProperty]
    private bool primaryPulse;

    // specs/ease-of-use R8.1/R8.4: Ctrl+Enter may run the primary; the tooltip names the shortcut.
    [ObservableProperty]
    private bool isPrimaryKeyboardSafe;

    // A longer description of the page's state, shown as the big button's tooltip.
    [ObservableProperty]
    private string? status;

    // specs/ease-of-use R8.4: Status, plus the Ctrl+Enter hint when the shortcut may run the primary.
    [ObservableProperty]
    private string? primaryToolTip;

    [ObservableProperty]
    private string backLabel = string.Empty;

    [ObservableProperty]
    private ICommand? backCommand;

    [ObservableProperty]
    private bool hasBack;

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

    // specs/ease-of-use R8.1: Ctrl+Enter. Runs the primary only when the page marks it safe, so the
    // shortcut drafts, runs the agent or runs checks but never applies, approves, commits or pushes.
    [RelayCommand]
    private void RunPrimaryFromKeyboard()
    {
        if (_page is { FlowPrimaryIsKeyboardSafe: true, FlowPrimaryCommand: { } command } && command.CanExecute(null))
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
        IsPrimaryEnabled = _page.FlowPrimaryCommand is not null;
        Status = _page.FlowStatus;
        PrimaryPulse = _page.FlowPrimaryPulse;
        IsPrimaryKeyboardSafe = _page.FlowPrimaryIsKeyboardSafe && _page.FlowPrimaryCommand is not null;
        PrimaryToolTip = !IsPrimaryKeyboardSafe ? Status
            : string.IsNullOrEmpty(Status) ? "Ctrl+Enter"
            : $"{Status}\nCtrl+Enter";

        if (_page.FlowBackLabel != null)
        {
            BackLabel = _page.FlowBackLabel;
            BackCommand = _page.FlowBackCommand;
        }
        else if (_page.FlowStep > FlowStep.Folder)
        {
            BackLabel = $"← {FlowCoordinator.DisplayName(_page.FlowStep - 1)}";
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
