using Paarde.Presentation.ViewModels.Flow;

namespace Paarde.Presentation.Contracts.Services;

// specs/spec-closed-loop R4.7: the Close dialog for Close with exceptions. It lists the open items
// with a note box each (VerifyItemViewModel.ExceptionNote) and returns true when the user closes.
public interface ICloseSpecDialog
{
    Task<bool> ShowAsync(VerifySpecViewModel verify);
}
