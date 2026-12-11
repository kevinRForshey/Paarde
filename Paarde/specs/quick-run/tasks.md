# Implementation tasks — Quick run

Implements `requirements.md` using `design.md`.

- [x] T1 `QuickSpec` in Core: `Save` (tasks.md + approved quick `spec.json`), `OpenTasks`, `MarkDone`;
      tests. _(R2.3, R3.3, R3.4)_
      Done 2026-12-11.
- [x] T2 `FlowCheckSettings`: move the Test step's check loading, timeout and additional-check parsing
      out of `TestViewModel` so Quick run runs the same commands. _(R4.1)_
      Done 2026-12-11.
- [x] T3 `IQuickRunAgent` / `PromptQuickRunAgent` over the shared `PromptViewModel`; make
      `SpecDraftRunner.PickDraft` public. _(R1.3, R2.1)_
      Done 2026-12-11.
- [x] T4 `QuickRunViewModel`: plan, build per task, test and fix up to 3 times, commit, push, Git
      step; stage, status and log; Stop, Start over; blocked while review is enforced. _(R1.4, R1.5,
      R2, R3, R4, R5, R6)_
      Done 2026-12-11.
- [x] T5 Spec step hosting (`SpecStepViewModel.QuickRun.cs`), DI registration, and the Avalonia card
      and "Quick prompt" buttons. _(R1.1, R1.2)_
      Done 2026-12-11.
- [x] T6 `QuickRunViewModelTests` (happy path, fix loop, gives up after 3 fixes, timeout, cancel, agent
      error, empty plan, conflict, push off, no upstream, not a repo, push failure, blank prompt, review
      enforced, start over) and Spec step tests for the card. _(R1–R6)_
      Done 2026-12-11.
- [ ] T7 WinUI card on the Spec step (parity with Avalonia). _(R1.1, R1.2)_
      Card and buttons added 2026-12-11 in `Paarde.WinUI/Views/SpecStepView.xaml`. Still to do:
      build `Paarde.Windows.slnx` and run `Paarde.WinUI.UiTests` on Windows, then tick.
