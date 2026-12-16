using Paarde.Core.Flow;

namespace Paarde.Presentation.ViewModels.Flow;

// specs/usability-improvement R6.1: the one name of each flow step, used wherever a step is named
// (rail, page header, footer, How Paarde works). The FlowStep members Folder, Implement and Git are
// code names and never reach the UI. FlowNamingTests (T1.1) holds both shells to this.
public static class FlowNames
{
    public const string Project = "Project";
    public const string Spec = "Spec";
    public const string Build = "Build";
    public const string Test = "Test";
    public const string Save = "Save";

    // The five steps, in flow order.
    public static IReadOnlyList<string> Steps { get; } = [Project, Spec, Build, Test, Save];

    public static string Step(FlowStep step) => step switch
    {
        FlowStep.Folder => Project,
        FlowStep.Spec => Spec,
        FlowStep.Implement => Build,
        FlowStep.Test => Test,
        FlowStep.Git => Save,
        _ => "Done",
    };
}
