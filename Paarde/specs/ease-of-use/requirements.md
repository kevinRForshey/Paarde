# Requirements — Ease of use: ready, start, recover

## Status

Draft, 2026-12-11 (proposed Epic 39). Builds on Epic 36 (`specs/sdd-workflow/`), Epic 37
(`specs/enforced-code-review/`), proposed Epic 38 (`specs/clean-flow-ui/`) and quick run
(`specs/quick-run/`). Not yet reviewed or approved.

**Goal:** a first-time user gets from "open Paarde" to "applied, tested, committed change" without
leaving the flow, without hitting a page that only says "not yet", and knowing they can take back
anything the agent did.

## Context and current state

From reading the code and rendering every flow page headlessly (`PAARDE_RENDER_SHOTS`), 2026-12-11:

- **Nothing checks the setup before the first prompt.** `ClaudeCliRunner.IsAvailableAsync` only
  checks that the executable is on PATH, and is only called when a prompt runs
  (`PromptViewModel.cs`). Whether the CLI is logged in is never checked. git isn't checked until
  the Save step. A new user's first failure happens in the middle of the flow.
- **Starting a spec offers five equal choices.** The describe card has Write it myself, Quick spec
  (just tasks), Quick prompt and Cancel, plus the footer's Draft requirements with agent. Quick
  prompt is also on the picker row. Nothing says which to pick or why.
- **Undo is hidden right after an apply.** `IApplyOrchestrationService.TryUndoLastApply` and
  `RevertAllApplied` work, but their buttons are on `ReviewPanelControl`, which the Build step
  shows only in the Review phase, *before* Apply. After Apply (phase `Applied`) and on Test there
  is no undo.
- **The rail leads to dead ends.** `FlowCoordinator.GetBlockedReason` only blocks steps when no
  project is open. With a spec whose design isn't approved, Build opens a page that just says
  "Approve the design first." and offers "Back to Spec", which doesn't open the phase that needs
  approving.
- **Test step setup competes with itself.** The command card fills in commands from
  `SuggestedChecks.Detect` when it recognizes the project. Above it, the run strip (from
  `IRunConfigurationDetector`) says "No run configuration found - add one on the Settings page".
  When nothing is recognized, **Save and run checks** is greyed out with no reason given.
- **The flow hides what a run costs and what the agent is doing.** `LlmRunResult` carries cost,
  tokens and duration, and the runner reports tool activity. `PromptViewModel.UsageSummary` and
  `ToolActivityLog` are only shown on the old Prompt/Compose views. The Build step shows a raw
  output box and an indeterminate progress bar.
- **Settings mixes basic and expert options on one page.** Theme and build commands sit beside
  per-language LSP rows, prompt template overrides, the Anthropic API key and Headroom.
- **The flow has almost no keyboard shortcuts.** Only Escape (cancel revise) and Ctrl+S (save edit)
  on the Spec step.
- **Visible defects in the renders:**
  - On the Spec step the Tasks phase tab is clipped to a sliver.
  - Task rows show the raw `_(R1.1)_` next to the R1.1 chip.
  - The spec picker's summary is cut to "Tasks …".
  - On the Tasks phase, with the design unapproved, the footer's "Approve the tasks ✓" looks
    enabled under a "Not yet" banner.
  - The Save step has both "Initialize a git repository" and a footer "Set up git".
- **The main path hasn't been run end to end with the real CLI** since Epics 36–37 (their manual
  passes T33 and T22 are open).

## Goals

1. Problems with the setup show on the Project step, each with a fix, before the first prompt.
2. Starting work is one prompt plus one clearly explained choice of how much planning to do.
3. Every apply can be undone from the step the user is on, until the work is committed.
4. No flow step opens to a page whose only content is "not yet".
5. The user always sees what the agent is doing and what it has cost.
6. The visible defects above are gone.

## Non-goals

- An extra agent call to choose how much planning a change needs. The recommendation (R2.3) is
  local and cheap.
- Undo after commit. Once committed, git is the history (`git revert` is out of scope).
- Changing approval gates, review modes or quiz rules (Epics 36–38).
- A page-by-page redesign. Epic 38 owns the visual pass.
- WinUI changes, except the follow-up tasks (W*) the user checks on Windows.

## Requirements

### R0 — Find the friction first

- **R0.1** Before Phase B, run the whole flow once with the real `claude` CLI on a small real
  project:
  - new spec → three approvals → Build → Test (with one failing check) → fix → Save;
  - then one quick run.
- **R0.2** Record every hesitation, wrong turn, error and wait longer than 10 s in
  `specs/ease-of-use/friction-log.md`, with the step, what happened and a screenshot reference.
- **R0.3** Anything in the log that this spec doesn't already cover becomes a new requirement here,
  or is explicitly deferred, before Phase B starts.

### R1 — Ready check on the Project step

- **R1.1** When a project is open, the Project step shows a **Ready to go** card with one row per
  check:
  1. **Agent:** the configured runner can be reached. For the Claude CLI: the executable is found
     and `--version` answers. For the Anthropic API: a key is stored.
  2. **Signed in:** for the Claude CLI, best-effort (see design §1). For the API, not shown.
  3. **git:** `git` is on PATH and the folder is a repository. Not a repository is a warning, not a
     failure.
  4. **Checks:** build and test commands are set, or recognized for this project.
- **R1.2** Each row is ✓, ⚠ or ✕ with one line of status. A row that isn't ✓ offers one action:
  - Agent: **How to install** (opens the install page) and **Choose executable…**
  - Signed in: **Copy login command** (`claude` then `/login`)
  - git: **Initialize a repository**
  - Checks: **Set commands** (inline, the same fields as the Test step's)
- **R1.3** The checks run when a project opens and on **Check again**. They take at most 5 s
  together, run in parallel and never block the page. Running rows show a spinner.
- **R1.4** ✕ on Agent disables the flow's agent actions (draft, build, quick run). Each disabled
  action says "Fix the agent setup on the Project step." Everything else stays usable.
- **R1.5** When a run fails with a sign-in error, the failure message says the agent isn't signed in
  and links to the Project step's Signed in row. The row then shows ✕ until **Check again**.
- **R1.6** When every row is ✓ (or ⚠ git), the card collapses to one line, "Ready to go ✓", that
  expands on click.

### R2 — One way to start

- **R2.1** The describe card has: the name box, the description box and a **How much planning?**
  choice with three options. Each option has a one-line explanation:
  - **Full spec** — "Requirements, design and tasks, each approved. For new features."
  - **Task list** — "Just the steps, approved before building. For small, clear changes."
  - **Just do it** — "The agent plans, builds, tests and commits on its own. For tiny fixes."
- **R2.2** The footer's primary button follows the choice: **Draft requirements →**, **Draft
  tasks →** or **Start quick run →**.
- **R2.3** Paarde pre-selects a recommendation and marks it "Suggested" (rules in design §2). The
  user's last explicit choice for the project wins over the suggestion.
- **R2.4** **Just do it** is disabled when code review is enforced (quick-run R1.5), with that
  reason shown on the option.
- **R2.5** "Write it myself" becomes a text link under the choice ("or write the requirements
  yourself"). The separate Quick prompt buttons on the describe card and the picker row are
  removed. The picker row keeps **+ New spec**.
- **R2.6** Every existing start command stays reachable by keyboard and through the choice.

### R3 — Undo in the flow

- **R3.1** After Apply, the Build step's Applied card shows **Undo these changes**. It names the
  number of files.
- **R3.2** The Test step shows **Undo the last apply** while there is an applied, uncommitted batch.
  It sits in the card's ⋯ menu, beside the outcome actions.
- **R3.3** Undo asks for confirmation, listing the files. It restores them through
  `TryUndoLastApply`, says what happened (restored, skipped because changed since, failed), and
  returns to the Build step's Ready phase for the same task.
- **R3.4** Undo also unticks the tasks that apply ticked in `tasks.md` (quick-run R3.3, Epic 36
  R6.4).
- **R3.5** After a commit on the Save step, undo for that batch is no longer offered.
- **R3.6** **Revert everything from this session** stays available, under Tools ▸ History only.

### R4 — No dead-end steps

- **R4.1** When Build can't run, the rail shows Build as **waiting**: a muted marker and a tooltip
  with the reason, for example "Build: approve the design first". It's still clickable.
- **R4.2** A blocked Build page names the blocker and has one primary action that goes straight to
  it, for example **Open the design →**, which opens the Spec step on that phase. It no longer just
  says "Back to Spec".
- **R4.3** With no spec open, Build says so and offers **Choose or start a spec →**.
- **R4.4** Test and Save are never blocked by spec state. They work on whatever is on disk.

### R5 — Test step setup

- **R5.1** Build and test commands are set in one place in the flow: the Test step's command card
  (or R1.2's Checks row, which edits the same settings).
- **R5.2** On the Test step the run strip is hidden until a run configuration exists. The "add one
  on the Settings page" message isn't shown in the flow.
- **R5.3** When nothing is recognized, the card says so: "Paarde doesn't recognize this kind of
  project. Type the commands you use, or leave both empty to skip checks." The primary button then
  reads **Skip checks →**. With either field filled in, it reads **Save and run checks**.
- **R5.4** One detector suggests both run configurations and check commands. Its suggestions cover
  everything `SuggestedChecks.Detect` covers today.

### R6 — See the agent work

- **R6.1** While the agent runs (spec drafting, Build, quick run), the card shows the latest tool
  activity as one line ("Reading src/Todo.cs", "Editing 2 files"), with elapsed time. The full
  output stays one click away (**Show output**).
- **R6.2** When a run finishes, the card shows its cost, tokens and duration, when the runner
  reported them ("$0.04 · 12.3k in / 1.1k out · 38 s").
- **R6.3** The Spec step shows the open spec's agent cost for this app session beside the picker. The
  rail's project name shows the project's total for this session in its tooltip. Totals are kept in
  memory only. Keeping them across restarts is out of scope (there's no per-folder flow session
  store yet).
- **R6.4** A runner that reports no cost shows no cost. It never shows "$0.00".

### R7 — Settings: basic first

- **R7.1** Settings opens on **Basic**: Theme, Agent (runner and executable), Build & test, Code
  review.
- **R7.2** **Advanced** (one expander, closed by default) holds:
  - Arguments
  - Anthropic API
  - Headroom
  - Code intelligence
  - Run configurations
  - Prompt template
  - Window backdrop
- **R7.3** A search box filters sections by name and label text.
- **R7.4** No setting is removed or renamed. Saved keys are unchanged.

### R8 — Keyboard

- **R8.1** **Ctrl+Enter** runs the flow footer's primary action when it is enabled and *safe*:
  - Safe means it navigates, drafts, runs the agent or runs checks.
  - It never fires a primary that applies changes, approves a phase, commits or pushes. That keeps
    Epic 35 R2.4's rule for Ctrl+Alt+Right. Those keep needing a click or Enter on the focused
    button.
  - In a multi-line box that already binds Ctrl+Enter, the box's binding wins.
- **R8.2** **Alt+1 … Alt+5** go to Project … Save (same rules as clicking the rail).
- **R8.3** **Ctrl+Shift+P** opens the command palette from flow pages, as it does from Tools pages.
- **R8.4** The shortcuts are listed in Tools ▸ Help: How Paarde works, and shown in the tooltips of
  the footer button and the rail steps.

### R9 — Defects

- **R9.1** The Spec step's phase control shows all three phases at every width ≥ 1000 px.
- **R9.2** Task rows don't show the raw requirement suffix (`_(R1.1)_`). The chip shows it once.
- **R9.3** The spec picker summary is readable (not cut mid-word) at 1000 px. Overflow uses a
  tooltip.
- **R9.4** On a locked phase the footer's primary button is disabled, or isn't the Approve button.
  It is never enabled when clicking it can't approve.
- **R9.5** The Save step's not-a-repository state has one "Initialize a git repository" action
  (the footer). The page explains what that does and centres nothing in empty space.
- **R9.6** Every phase, the task list included, can be edited by hand on the Spec step as Markdown,
  with the same Edit / Save / Cancel as Requirements and Design. A phase locked behind an
  unapproved earlier phase can still be written or edited by hand. The lock only holds back
  drafting with the agent and approving. The separate task editor stays in the phase's ⋯ menu.
- **R9.7** Requirement coverage never stands between the user and the spec. The Tasks card shows it
  as one quiet line, the uncovered IDs one click away, and shows nothing when the list has no tasks
  yet. Approving tasks with gaps still asks first.

## Non-functional requirements

- **NFR-1** Logic lives in `Paarde.Core` / `Paarde.Presentation`, with unit tests. Views only bind.
- **NFR-2** The flow render test gets checkpoints for: the ready card (all ✓, and an ✕ row), the
  describe card's planning choice, Build Applied with Undo, a blocked Build, Test with no
  recognized project, and Settings Basic. It passes with no binding errors, and Epic 38's resource
  test passes.
- **NFR-3** Ready checks spawn at most one process per check, with a 5 s timeout. They never send a
  prompt or spend tokens.
- **NFR-4** All new controls have accessible names and work by keyboard alone.
- **NFR-5** Both solutions build with 0 warnings. Test pass counts don't drop.
