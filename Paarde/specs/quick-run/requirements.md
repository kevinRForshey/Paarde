# Requirements — Quick run (one prompt to a pushed commit)

A "Quick prompt" on the Spec step: the user types one prompt, and the agent plans a short task list,
builds it, runs the project's checks, fixes failures, then commits and pushes. The user ends up on the
Git step with the result. It is for small changes where the full requirements → design → tasks flow is
too much.

### R1 — Starting a quick run

- **R1.1** The Spec step offers "Quick prompt" next to "+ New spec" and on the describe card. It opens
  a card in place of the picker and the workspace. "Back to specs" closes the card without stopping a
  run in progress.
- **R1.2** The card has a multi-line prompt, a "Push when the checks pass" option (on by default), and
  Start and Stop. The flow footer's primary button starts or stops the run.
- **R1.3** Every agent run goes through the shared prompt runner, so it shows in History and its live
  output shows on the card.
- **R1.4** Start is disabled when the prompt is blank or no project folder is open.
- **R1.5** Quick run applies changes without a manual review. When code review is enforced for the
  project, Start is disabled and the card says why.

### R2 — Plan

- **R2.1** The agent writes `specs/<slug>/tasks.md` for the prompt, using the quick-spec prompt.
- **R2.2** A plan with no open tasks, or no plan at all, stops the run with a message.
- **R2.3** The plan is saved as a quick spec (`spec.json` kind Quick) with its task list approved. It
  appears in the Spec step's picker afterwards like any other spec.

### R3 — Build

- **R3.1** Tasks are built one per agent run, in document order, with the Build step's prompt.
- **R3.2** Each run's proposed changes are applied with no dialogs. Protected paths are skipped and
  listed. A conflict or failed write stops the run and names the files.
- **R3.3** Each task is ticked in `tasks.md` once its changes are on disk.
- **R3.4** A task is ticked even when the agent changed nothing. If a task can't be ticked, the run
  stops instead of building it again.

### R4 — Test and fix

- **R4.1** The checks are the Test step's: the build command, the test command and the additional
  checks from Settings. If none are set, the Test step's suggested checks for the project are used. If
  there are none at all, the run says nothing was tested and continues.
- **R4.2** The checks run in order and stop at the first failure. A check that times out counts as
  failed.
- **R4.3** Failures go back to the agent with the Fix prompt and the failure output. The fix is
  applied and the checks run again, up to 3 times. If they still fail, the run stops and nothing is
  committed.

### R5 — Commit and push

- **R5.1** When the checks pass, the files this run applied and the spec's `tasks.md` and `spec.json`
  are staged and committed. Nothing else in the working tree is staged.
- **R5.2** The commit message uses the Git step's template, with the spec name and the built tasks.
- **R5.3** The branch is pushed (never forced), setting the upstream when there isn't one. If HEAD is
  detached, the run commits and says it didn't push.
- **R5.4** With "Push when the checks pass" off, the run commits only.
- **R5.5** If the folder isn't a git repository, the run finishes with the changes on disk and says so.
- **R5.6** The Spec, Build and Test steps are marked done and the flow moves to the Git step.

### R6 — Progress and stopping

- **R6.1** The card shows the current stage, a one-line status and a log of what has happened.
- **R6.2** Stop cancels the current agent run or check and ends the run. The log says which files were
  already changed.
- **R6.3** A failure shows its reason on the card. "Start over" clears a finished run.

### R7 — An empty prompt, and bigger work goes through the spec flow

- **R7.1** The card's prompt box is empty and editable whenever no prompt is waiting in it. Starting
  a run moves the prompt out of the box into a "Working on" line above the run's progress, so the box
  is empty again (and can be typed into) while the run goes on and after it ends.
- **R7.2** A prompt longer than the Task list limit of the planning suggestion (`PlanningSuggester`,
  over 60 words) is not run unattended. It becomes a new full spec whose requirements the agent
  drafts, opened on the Spec step for review, as if "Full spec" had been chosen.
- **R7.3** The quick plan asks for as few tasks as the change needs. When the plan has more than
  `QuickRunViewModel.MaxQuickTasks` (6) open tasks, nothing is built: the plan is saved as a quick spec
  whose task list is not approved, and it opens on the Spec step's Tasks phase for review. Approving
  it and building is then the normal spec-driven flow.
- **R7.4** Either hand-off says why on the card's log and in the Spec step's help line, and changes
  no file outside the new spec.
