namespace Paarde.Core.Models;

// specs/code-mode T2: the two ways of working in Paarde. Spec is the guided spec-driven flow
// (Project -> Spec -> Build -> Test -> Save); Code is the editor-first layout with free-form agent
// chat. It lives in Core, not Presentation, because RunSession records which mode a run came from
// (R5.7). Spec is 0 so default(WorkMode) and every pre-existing session mean Spec.
public enum WorkMode
{
    Spec = 0,
    Code = 1,
}
