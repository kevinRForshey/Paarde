# Requirements — Usability improvement

## Context

Paarde guides a change through five steps (Project → Spec → Build → Test → Save). Even its developer
finds it hard to tell what each step is for, what to do next and why a control is unavailable. The
ease-of-use spec (`specs/ease-of-use/`) added a ready check on the Project step, a "How much
planning?" choice, undo in the flow, no dead-end steps and a Basic/Advanced split in Settings. Even
with those:

- A step's page doesn't say what the step is for or what the user should do next.
- Several disabled buttons and empty states give no reason and no way forward.
- There is no guided introduction for someone opening Paarde for the first time.
- Terms such as phase, spec, task, apply and review are used without explanation.
- Token optimization (Headroom compression and prompt routing) sits under Settings ▸ Advanced ▸
  Headroom. A user has to know it exists, find it and work through a separate setup panel. Nothing
  in the flow suggests it or shows whether it is on.

This spec is for any Paarde user, especially a first-time one. It makes the flow explain itself and
makes token optimization a visible, one-checkbox choice inside the flow.

## Requirements

### R1 — Where am I, what next

- **R1.1** Every flow step's page shows a one-sentence description of what the step is for.
- **R1.2** Every flow step's page shows a "Next:" line naming the single action that moves the work
  forward from the current state.
- **R1.3** The "Next:" line changes whenever the step's state changes (for example, after a phase
  is approved or a change is applied).
- **R1.4** The step rail marks each step as done, current or not started, and the three states can
  be told apart without relying on color alone.
- **R1.5** Hovering over or focusing a step in the rail shows its one-sentence description and, if
  the step is blocked, the reason.
- **R1.6** On the Spec step, the page shows which phase (requirements, design or tasks) is open and
  how many of the three phases are approved.

### R2 — Explain every unavailable control

- **R2.1** Every disabled button and menu item in the flow has a tooltip that says why it is
  disabled.
- **R2.2** Every disabled control whose blocker the user can fix names the fix or offers a link
  that goes straight to it.
- **R2.3** Every empty state in the flow (no project, no spec, no changes, no test commands, no
  commits) has a sentence saying what would appear there and one action to get started.
- **R2.4** Every error message shown in the flow says what went wrong and what the user can do next,
  in plain language.

### R3 — Hints

- **R3.1** Every interactive control in the flow has a tooltip that says what it does.
- **R3.2** Each flow step shows at most one inline hint at a time, about the next thing to do on
  that step.
- **R3.3** The user can dismiss an inline hint, and a dismissed hint stays hidden after a restart.
- **R3.4** One setting turns all inline hints off and on. Turning it on again shows every hint that
  was dismissed.
- **R3.5** Hints are on by default for a new user.
- **R3.6** Every term Paarde uses for its own concepts (spec, phase, requirement, task, apply,
  review, run configuration, Headroom) is explained in a glossary in Tools ▸ Help.
- **R3.7** The first time one of the glossary terms appears in a step's heading or hint, the user
  can open its glossary entry from there.

### R4 — Guided tour

- **R4.1** The first time Paarde starts, it offers a short guided tour of the flow, and the user can
  decline it.
- **R4.2** The tour visits each of the five flow steps in order and highlights the control the user
  uses there.
- **R4.3** The tour has no more than eight stops.
- **R4.4** The user can leave the tour at any stop, and leaving does not change any project, spec or
  setting other than recording that the tour was seen.
- **R4.5** The tour can be restarted at any time from Tools ▸ Help and from the command palette.
- **R4.6** The tour is offered automatically only once per user.

### R5 — Optimize token usage from the flow

- **R5.1** The Project step shows an **Optimize token usage** checkbox whenever a project is open.
  Using it does not require opening Settings.
- **R5.2** When **Optimize token usage** is off, it is marked "Recommended" and has a one-sentence
  explanation of what it saves.
- **R5.3** Ticking **Optimize token usage** turns on every optimization in the bundle defined by
  R5.9.
- **R5.4** Unticking **Optimize token usage** turns off every optimization it turned on and leaves
  the rest of the user's settings unchanged.
- **R5.5** If an optimization in the bundle needs setup that is missing (for example, the Headroom
  CLI isn't installed, the proxy isn't running or the project isn't wired), the Project step lists
  the missing steps, each with its one action, without leaving the flow.
- **R5.6** Until every required setup step succeeds, the checkbox shows "Setup needed". Prompts are
  never sent through an optimization that isn't working.
- **R5.7** The checkbox and the matching options in Settings always show the same state. Changing
  either one updates the other.
- **R5.8** The choice is saved, so it is still in effect after Paarde restarts.
- **R5.9** The bundle includes routing all prompts through Headroom (headroom-setup-flow R3). The
  other optimizations in the bundle are settled by the open questions below. Each one is listed
  in the checkbox's tooltip.
- **R5.10** The flow shows whether token optimization is on for every agent run: on the Project
  step and beside each run's cost and token summary.
- **R5.11** When the runner reports how many tokens an optimization saved, the run summary shows it.
  When it doesn't, no savings figure is shown.
- **R5.12** If Headroom fails while optimization is on, the run fails with a message that says
  Headroom failed and offers to fix the setup or turn optimization off.

### R6 — Plain language

- **R6.1** Every flow step and every action in the flow has a single name, and that name is the same
  wherever it appears (rail, page heading, buttons, tooltips, command palette, help).
- **R6.2** Every flow step heading and primary button label starts with a verb or names the step,
  and none uses an internal code identifier.
- **R6.3** No user-visible text in the flow shows a raw identifier, file-format marker or exception
  type unless it is inside an expandable "Details" section.

### R7 — Both front ends

- **R7.1** Every requirement above works the same in the Avalonia and WinUI front ends.
- **R7.2** Hint, tour, glossary and status text is the same in both front ends.
- **R7.3** Hint dismissals, the tour-seen flag and the token optimization choice are stored in the
  shared settings, so both apps see the same values.

## Acceptance criteria

- **AC-1** On a fresh profile, a first-time user offered the tour can open a project, draft and
  approve a spec, build, apply, test and commit a small change without opening Settings or outside
  documentation.
- **AC-2** On every flow step, in every state that the flow's tests cover, the page shows a purpose
  line and a "Next:" line (R1.1, R1.2).
- **AC-3** An automated check finds no disabled control in the flow without a reason tooltip, and no
  empty state without an action (R2.1, R2.3).
- **AC-4** With Headroom not installed, ticking **Optimize token usage** on the Project step shows
  the missing setup steps there. After they succeed, the next agent run is routed through Headroom
  and its summary says optimization is on (R5.1, R5.5, R5.10).
- **AC-5** Ticking the checkbox on the Project step updates Settings, and changing the setting in
  Settings updates the checkbox (R5.7).
- **AC-6** With optimization on and the Headroom proxy stopped and unable to start, a run fails with
  a message naming Headroom and offering both fixes. No prompt is sent (R5.6, R5.12).
- **AC-7** A dismissed hint stays hidden after restart. Turning hints back on restores it (R3.3,
  R3.4).
- **AC-8** The tour starts automatically once on a fresh profile, not on the next start, and can
  be restarted from Tools ▸ Help (R4.1, R4.5, R4.6).
- **AC-9** Both solutions build with 0 warnings, and test pass counts don't drop.

## Non-goals

- Redoing what ease-of-use already delivered: the ready check, planning choice, undo, blocked-step
  handling, Settings Basic/Advanced split and keyboard shortcuts.
- A visual redesign of the flow pages (clean-flow-ui and fluent-design-pass own that).
- Installing uv on the user's behalf (headroom-setup-flow R1.2 still applies).
- New token optimizations that Paarde would have to build itself. This spec only bundles and
  surfaces optimizations that already exist.
- Translating the user interface into other languages.
- Video tutorials or external documentation.

## Open questions

- **Q1** Which optimizations besides Headroom routing belong in the bundle (R5.9)? Candidates: a
  cheaper default model for spec drafting, turning off agent read tools when inlined context is
  enough, and shorter prompt templates.
- **Q2** Should **Optimize token usage** be on by default for new users when Headroom is already
  installed, or always need an explicit opt-in?
- **Q3** Should the checkbox also be shown outside the Project step, for example in the status bar,
  so it can be changed without going back to Project?
- **Q4** Should the guided tour use a sample project, or run against the user's own open project?
- **Q5** Is "Optimize token usage" the final label, or should it name Headroom?
