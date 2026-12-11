using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Paarde.Presentation.ViewModels.Planning;

// specs/ease-of-use R2.1: one of the describe card's three "How much planning?" options.
public sealed partial class PlanningOptionViewModel : ObservableObject
{
    private readonly Action<PlanningLevel> _select;

    public PlanningOptionViewModel(PlanningLevel level, string label, string help, Action<PlanningLevel> select)
    {
        Level = level;
        Label = label;
        Help = help;
        _select = select;
    }

    public PlanningLevel Level { get; }

    public string Label { get; }

    public string Help { get; }

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private bool isSuggested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabled), nameof(HelpText))]
    [NotifyCanExecuteChangedFor(nameof(SelectCommand))]
    private string? disabledReason;

    public bool IsEnabled => DisabledReason is null;

    // R2.4: a disabled option says why in place of its explanation.
    public string HelpText => DisabledReason ?? Help;

    public string AccessibleName => $"{Label}: {Help}";

    [RelayCommand(CanExecute = nameof(IsEnabled))]
    private void Select() => _select(Level);
}
