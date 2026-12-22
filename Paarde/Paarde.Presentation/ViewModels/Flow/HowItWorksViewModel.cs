using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Models;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/sdd-workflow R9.1: the How Paarde works card on the Project step - the five steps and the
// three spec phases, one line each. It shows until the first spec is finished (Save's Finish) or
// it's dismissed; Tools ▸ Help shows it again. One instance, shared by the Project page and the
// shell's Tools menu.
public sealed partial class HowItWorksViewModel : ObservableObject
{
    private readonly ILocalSettingsService _settings;
    private readonly IWorkModeService? _workMode;

    // Tools ▸ Help asked for it, so it shows even after the first spec.
    private bool _requested;

    [ObservableProperty]
    private bool isVisible;

    public HowItWorksViewModel(ILocalSettingsService settings, IWorkModeService? workMode = null)
    {
        _settings = settings;
        _workMode = workMode;
    }

    // specs/code-mode R7.1: one line about Code mode, pointing at the switch, with a link that switches.
    public static string CodeModeLine => "WorkMode_HowItWorks".Resolve();

    public static string TryCodeModeLabel => "WorkMode_TryCodeMode".Resolve();

    public bool CanTryCodeMode => _workMode is not null;

    [RelayCommand]
    private void TryCodeMode() => _workMode?.Set(WorkMode.Code);

    public IReadOnlyList<HowItWorksLine> Lines => FlowGuidance.HowItWorks;

    public IReadOnlyList<HowItWorksLine> Shortcuts => FlowGuidance.Shortcuts;

    public async Task LoadAsync()
    {
        var finished = await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.HasCompletedFirstSpec) ?? false;
        var dismissed = await _settings.ReadSettingAsync<bool?>(FlowSettingsKeys.HowItWorksDismissed) ?? false;
        IsVisible = !dismissed && (_requested || !finished);
    }

    public async Task ShowAsync()
    {
        _requested = true;
        IsVisible = true;
        await _settings.SaveSettingAsync(FlowSettingsKeys.HowItWorksDismissed, false);
    }

    [RelayCommand]
    private async Task DismissAsync()
    {
        _requested = false;
        IsVisible = false;
        await _settings.SaveSettingAsync(FlowSettingsKeys.HowItWorksDismissed, true);
    }
}
