using System.Collections.ObjectModel;

using Paarde.Core.ViewModels;

namespace Paarde.Presentation.ViewModels.Tutorial;

// The Review panel's step-by-step walk through one file's changes: the steps, which one
// Previous/Next point at, and the "Step X of Y" readout. Shared by both front ends'
// ReviewFileDetailControl, which only scroll and copy these values onto their controls.
public sealed class ReviewStepNavigator
{
    public ObservableCollection<TutorialStepViewModel> Steps { get; } = [];

    public int CurrentIndex { get; private set; }

    public bool HasSteps => Steps.Count > 0;

    public bool CanGoPrevious => CurrentIndex > 0;

    public bool CanGoNext => CurrentIndex < Steps.Count - 1;

    public int Position => CurrentIndex + 1;

    public string Label => $"Step {Position} of {Steps.Count}";

    // A new file starts at its first step: there's no "current step" that should survive
    // switching files.
    public void Load(IEnumerable<TutorialStepViewModel> steps)
    {
        Steps.Clear();
        foreach (var step in steps)
        {
            Steps.Add(step);
        }

        CurrentIndex = 0;
    }

    // False (and nothing changes) when index is outside the steps.
    public bool GoTo(int index)
    {
        if (index < 0 || index >= Steps.Count)
        {
            return false;
        }

        CurrentIndex = index;
        return true;
    }

    public bool GoPrevious() => GoTo(CurrentIndex - 1);

    public bool GoNext() => GoTo(CurrentIndex + 1);

    // A jump request's hunk, found by reference among the loaded steps; false when none matches.
    public bool GoTo(ProposedHunk target)
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            if (ReferenceEquals(Steps[i].Hunk, target))
            {
                return GoTo(i);
            }
        }

        return false;
    }
}
