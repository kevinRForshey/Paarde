using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Contracts.Services;

// specs/spec-closed-loop R3.4: the three ways out of the Impact dialog.
public enum ChangeImpactOutcome
{
    Cancel,
    ApproveOnly,
    ReopenAndApprove,
}

// Shows the Impact dialog for a changed requirements.md before it's approved.
public interface IChangeImpactDialog
{
    Task<ChangeImpactOutcome> ShowAsync(ChangeImpactViewModel impact);
}
