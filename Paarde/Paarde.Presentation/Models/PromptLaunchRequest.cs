using Paarde.Core.Contracts.Services;
using Paarde.Core.Models;

namespace Paarde.Presentation.Models;

// Navigation parameter from the History page to the Prompt page, to re-run or fork a past
// session. Carries the user's raw prompt text and working directory - not the fully composed
// prompt actually sent to the CLI (RunSession.Prompt) - so PromptViewModel's normal pipeline
// (instruction template, preset/depth, context files) applies fresh rather than being doubled up.
// AutoRun distinguishes "Re-run" (true: load and immediately send) from "Fork" (false: load into the
// text box for the user to edit before sending).
//
// SummaryTitle/SummaryItems are the guided flow's plain-language version of the request ("Build 3
// items from login-page" plus the items), which the Build step shows instead of the raw prompt.
// Kind is recorded on the RunSession, so spec drafts (R4.4) are labelled in History. Target is the
// spec task the Build step launched, passed on with the result so applying it is traced
// (specs/spec-closed-loop R2.1).
public record PromptLaunchRequest(
    string PromptText,
    string WorkingDirectoryPath,
    bool AutoRun,
    string? SummaryTitle = null,
    IReadOnlyList<string>? SummaryItems = null,
    RunKind Kind = RunKind.Build,
    BuildTarget? Target = null);
