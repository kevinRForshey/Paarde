using CommunityToolkit.Mvvm.Messaging;
using Paarde.Presentation.Contracts.Services;
using Paarde.Presentation.Strings;

namespace Paarde.Presentation.ViewModels;

// specs/enforced-code-review T14: the review gate in front of Apply. Kept in its own file so the
// main view model stays inside the size budget.
public partial class TutorialViewModel
{
    private IReviewGateSource? _reviewGate;

    // Set by CodeReviewViewModel. Null means no review is enforced.
    public IReviewGateSource? ReviewGate
    {
        get => _reviewGate;
        set
        {
            if (_reviewGate is not null)
            {
                _reviewGate.GateChanged -= OnReviewGateChanged;
            }

            _reviewGate = value;
            if (value is not null)
            {
                value.GateChanged += OnReviewGateChanged;
            }

            OnReviewGateChanged(this, EventArgs.Empty);
        }
    }

    private bool CanApplySelected() => _reviewGate?.CanApplyAll() != false;

    // R5.8: the command's CanExecute drives the button, but a shortcut or the palette can still
    // reach ApplySelectedAsync, so it checks again here.
    private bool ReviewBlocksApply()
    {
        if (_reviewGate is null || _reviewGate.CanApplyAll())
        {
            return false;
        }

        ApplyStatusMessage = _reviewGate.BlockingReason ?? "Review_ApplyBlocked".Resolve();
        return true;
    }

    private void OnReviewGateChanged(object? sender, EventArgs e)
    {
        ApplySelectedCommand.NotifyCanExecuteChanged();
        WeakReferenceMessenger.Default.Send(new ReviewGateChangedMessage());
    }
}
