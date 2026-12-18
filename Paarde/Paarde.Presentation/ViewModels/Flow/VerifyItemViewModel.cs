using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paarde.Core.Specs;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/spec-closed-loop T25: one row of the Verify card. The ⋯ menu's Sign off… and Mark not met…
// use NoteDraft; Close with exceptions uses ExceptionNote (R4.6, R4.7).
public sealed partial class VerifyItemViewModel(VerificationItem item, bool hasUserVerdict, VerifySpecViewModel owner) : ObservableObject
{
    public VerificationItem Item { get; } = item;

    public string Id => Item.Id;

    public string Text => Item.Text;

    public EvidenceKind Evidence => Item.Evidence;

    public string EvidenceText => VerificationMarkdown.EvidenceText(Item.Evidence);

    public string? Detail => Item.Detail;

    public bool HasDetail => !string.IsNullOrWhiteSpace(Item.Detail);

    public IReadOnlyList<string> References => Item.References;

    public bool HasReferences => Item.References.Count > 0;

    public bool IsOpen => Item.IsOpen;

    // Clear is only offered when there's a user verdict to clear.
    public bool HasUserVerdict { get; } = hasUserVerdict;

    [ObservableProperty]
    private string noteDraft = string.Empty;

    [ObservableProperty]
    private string exceptionNote = string.Empty;

    partial void OnExceptionNoteChanged(string value) => owner.OnExceptionNoteChanged();

    [RelayCommand]
    private void SignOff() => owner.SetUserVerdict(this, met: true);

    [RelayCommand]
    private void MarkNotMet() => owner.SetUserVerdict(this, met: false);

    [RelayCommand]
    private void Clear() => owner.SetUserVerdict(this, met: null);
}
