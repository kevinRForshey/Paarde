# Design — Quick run

## Shape

```
SpecStepView (Avalonia)  ──binds──▶  SpecStepViewModel.QuickRun : QuickRunViewModel
                                                │
          ┌──────────────┬──────────────┬──────┴───────┬──────────────┬──────────────┐
   IQuickRunAgent   QuickSpec (Core)  IApplyOrchestration  IBuildTestRunner   IGitService
   (PromptViewModel)  plan/tick files  Service (no dialogs)  FlowCheckSettings  stage/commit/push
```

- `QuickRunViewModel` (Presentation) runs the pipeline: Plan → Build (per task) → Test ⇄ Fix (≤ 3) →
  Commit → Push. It calls the services directly, not the pages' commands, because those commands open
  confirmation dialogs that would block an unattended run.
- `IQuickRunAgent` / `PromptQuickRunAgent` runs one prompt through the singleton `PromptViewModel`.
  It clears the result store, loads the launch request and awaits the run, then returns the proposed
  files. A Warning or Error status maps to cancelled or failed. Tests use a fake agent.
- `QuickSpec` (Core) saves the plan as an approved quick spec, lists open tasks and ticks a task by ID.
- `FlowCheckSettings` (Presentation) is the Test step's check list and timeout, now shared by both.
- `SpecDraftRunner.PickDraft` is now public so the plan is picked the same way a quick spec draft is.
- `SpecStepViewModel.QuickRun.cs` hosts the card: `ShowQuickRun` hides the describe card, picker and
  workspace, and the footer shows the Quick run's label, command and status. When a run ends, the spec
  list is read again.

## Decisions

- **No review step.** The point is one prompt to a pushed commit. Because of that, Quick run is
  disabled while code review is enforced (R1.5) instead of bypassing the policy.
- **Stage only what the run wrote** (R5.1), so unrelated work in the tree never ends up in the commit.
- **Stop on unticked tasks** (R3.4): the build loop re-reads `tasks.md` each round, so a task that
  can't be ticked would otherwise be built forever.
- **Fix prompt gets no open tasks**: by then every task is ticked, and the failure output is the
  context the agent needs.
- **Both front ends** show the same card over the shared view model: Avalonia (`SpecStepView.axaml`)
  and WinUI (`SpecStepView.xaml`, x:Bind through `ViewModel.QuickRun`).
- **Too big for a quick run** (R7): two checks, both cheap. Before planning, a prompt over the
  planning suggestion's Task list limit (60 words) goes straight to a full spec, with no agent call.
  After planning, a plan over `MaxQuickTasks` (6) is saved as an unapproved quick spec and opens on
  its Tasks phase. The quick plan prompt (`SpecPrompts.QuickRunTasks`) asks for as few tasks as
  needed and not to squeeze bigger work under the limit. `QuickRunViewModel.HandedOff` replaces
  `Finished` for these, and `SpecStepViewModel.QuickRun.cs` opens the spec and shows why.
