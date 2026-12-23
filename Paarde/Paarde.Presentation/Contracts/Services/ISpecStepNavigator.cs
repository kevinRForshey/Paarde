using Paarde.Core.Specs;

namespace Paarde.Presentation.Contracts.Services;

// specs/ease-of-use R4.2, R4.3: lets another step send the user to the Spec step on a given phase
// ("Open the design →" from a blocked Build). A go-between, because SpecStepViewModel already
// depends on BuildStepViewModel and the reverse would be a cycle.
public interface ISpecStepNavigator
{
    // Raised after the Spec step is shown, with the phase to select (null: whatever it suggests).
    event EventHandler<SpecPhase?>? PhaseRequested;

    // specs/code-mode T18 (R8.2): raised by StartNewSpec; the Spec step fills its describe card.
    event EventHandler<NewSpecRequest>? NewSpecRequested;

    void ShowPhase(SpecPhase? phase);

    // specs/code-mode T18 (R8.2, R8.5): shows the Spec step's describe card filled with name and
    // description. False when a draft is running, or (unless replace) the card already has text, so
    // the caller can ask first. Never starts the draft (R8.3).
    bool StartNewSpec(string name, string description, bool replace = false);
}

public sealed class NewSpecRequest(string name, string description, bool replace)
{
    public string Name { get; } = name;

    public string Description { get; } = description;

    public bool Replace { get; } = replace;

    // Set by the Spec step when it took the request.
    public bool Started { get; set; }

    // Set by the Spec step when it refused because a draft is running (asking won't help).
    public bool Drafting { get; set; }
}
