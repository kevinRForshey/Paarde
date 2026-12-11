# Straight to prompt

Add a "Quick task" path to the Spec step for small changes. You type one prompt, Claude turns it into a short task-list plan, you can edit and approve that plan, and the Build step implements it the same way it implements a full spec. The Requirements and Design phases are skipped. Today every change has to go through the full requirements → design → tasks spec, which is too much for a small fix or tweak. This mode keeps the plan → build → review flow and the record of what was done, without the large documents.

## Tasks

- [ ] T1 Add a `QuickTask` spec kind in Paarde.Core: `spec.json` gets a `kind` field (`full` by default, or `quick`), and an existing `spec.json` without the field still loads as `full`
  - [x] T1.1 Test that a quick spec's `kind` survives a save and reload, and that an old `spec.json` without `kind` loads as `full`
- [ ] T2 Add `QuickPlanService.CreatePlanAsync(prompt, token)`: run the Claude CLI once with a prompt that asks for 1–10 small checklist tasks, and return the parsed tasks.md text. A blank prompt is rejected before the CLI runs, and the token is passed through to the CLI
  - [ ] T2.1 Test with a fake CLI runner: the reply becomes a `- [ ] T1 …` checklist, a blank prompt throws without calling the runner, a reply with no checklist items is reported as an error, and cancelling stops the call
- [ ] T3 Add `QuickTaskWriter`: create `specs/{name}/` with the original prompt saved as the opening paragraph of `tasks.md`, the generated checklist under `## Tasks`, and a `spec.json` with `kind: quick` and only the Tasks phase. Suggest the name from the prompt with the existing spec-name rules, and add `-2`, `-3`… if the name is already taken
  - [ ] T3.1 Test in a temporary directory: the folder holds only `tasks.md` and `spec.json`, the prompt text is kept, and a name clash gets a suffix instead of overwriting the existing folder
- [ ] T4 Make the spec list and the plan checklist accept a quick spec: show it with a "Quick" badge, don't ask for the missing requirements.md or design.md, and treat its Tasks phase as the only phase that needs approval
  - [ ] T4.1 Test that a quick spec appears in `Specs`, opens with no Requirements or Design phase, and loads its tasks into the plan checklist
- [ ] T5 Add `QuickTaskViewModel` in Paarde.Presentation with the `EnteringPrompt`, `Planning`, `ReviewingPlan` and `Failed` states, a `Prompt` property, a `CreatePlanCommand` that can run only for a non-blank prompt while nothing is running, and a `CancelCommand`
  - [ ] T5.1 Test with a fake `QuickPlanService` that the states change in the right order, the command is disabled for a blank prompt, a failure shows the error message, and cancelling during planning writes nothing
- [ ] T6 In the `ReviewingPlan` state, let the user edit, delete and reorder tasks and add one. `RegenerateCommand` asks for a new plan from the same prompt, and `ApproveCommand` saves the folder through `QuickTaskWriter` and marks the Tasks phase approved
  - [ ] T6.1 Test that edits end up in the saved tasks.md, that Approve is disabled when the plan has no tasks, and that Regenerate replaces the draft without writing anything
- [ ] T7 After approval, hand the quick spec to the existing Build step exactly as an approved full spec is handed over, so tasks are built, ticked off with a dated "Done" note and reviewed through the normal Review flow
  - [ ] T7.1 Test that `SpecStepViewModel` moves to the Build step with the quick spec selected and that its task IDs reach the build prompt
- [ ] T8 Add `QuickTaskCommand` and `ShowQuickTask` to `SpecStepViewModel`, and hide the describe, picker and workspace areas while the quick-task card is open
- [ ] T9 In Paarde.Avalonia, add a **Quick task** button next to **+ New spec**, and a card bound to `QuickTask` with a multi-line prompt `TextBox` (`AutomationProperties.Name="Quick task prompt"`), **Create plan** and **Cancel**, an indeterminate `ProgressBar` while planning, the editable plan with **Approve and build**, **Regenerate** and **Back**, and an error `ui:InfoBar` with **Try again**
- [ ] T10 Add a headless Avalonia UI test with a fake CLI: entering a prompt, approving the plan and starting the build creates `specs/{name}/tasks.md`, shows the spec with the Quick badge, and opens the Build step
- [ ] T11 Confirm that `Paarde.slnx` and `Paarde.Windows.slnx` both build with 0 warnings and that test pass counts haven't dropped, `PresentationAssemblyReferenceTests` included