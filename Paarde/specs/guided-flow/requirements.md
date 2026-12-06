# Requirements — Guided flow: Folder → Spec → Implement → Test → Git

## Status

Draft, 2026-12-05. Proposed as Epic 35 (`ROADMAP.md`). Not started. Builds on Epic 33
(`specs/spec-working-set/`: Specs page, working list, New Spec, spec editor) and Epic 34
(`specs/spec-driven-flow/`: Implement page, implementation requests, agent claims, verify,
`SpecFlowCoordinator`). Where this spec and Epic 34 disagree, this spec wins. The overrides are
listed in Epic 34's "Amended by Epic 35" section.

**Goal:** make the app feel like one continuous flow from start to finish, instead of a set of
pages the user has to know how to combine:

```
 ① Folder ──▶ ② Spec ──▶ ③ Implement ──▶ ④ Test ──┬──▶ ⑤ Git ──▶ done
                ▲             ▲                     │
                │             └──── fix & re-run ───┤
                └────────── rework the spec ────────┘
```

1. **Folder:** open the working directory, or resume where you left off.
2. **Spec:** decide what to do with the spec: create it, draft or revise it (by hand or with the
   agent), and choose which items to implement.
3. **Implement:** send, review and apply (Epic 34).
4. **Test:** run the project's checks and verify the items the agent says it finished. Then
   **decide**: fix and re-implement, rework the spec, or continue.
5. **Git:** a new page to review the changes, commit them on a branch, and push (optionally open a
   PR).

Steps 2–4 repeat until the spec is done.

## Context and current state

Confirmed by direct inspection, 2026-12-05:

- **Pages today:** Flow/Wizard mode shows Home, Explorer, Specs (Epic 33, not built yet), ToDo,
  Compose, Review, Terminal, History and Settings. Editor-focused mode shows the same list without
  Home / Compose / Review. Epic 34 (draft) replaces Compose / Review with **Implement** in both
  modes and adds a **flow bar** (Folder → Spec → ToDo → Implement → Verify) to Specs, ToDo and
  Implement.
- **Home:** `MainViewModel` is the Flow/Wizard landing page, with recent runs and recent
  projects (`IRunSessionStore`).
- **Build / test:** `IBuildTestRunner` (`ProcessCommandRunner`) runs any command. Settings
  holds a build command and a test command (`BuildTestSettingsKeys`).
  `TutorialViewModel` can already run both after an apply, keeps the last failure, and has
  **Send build/test errors to Claude**. Run configurations (`IRunConfigurationDetector`,
  `RunPanelViewModel`, Epic 20) detect build commands per project.
- **Git:** `IGitStatusService` / `GitStatusService` shells out to the `git` CLI (no native
  library). It can report status (`--porcelain`, branch name) and **stage** files after an
  apply. It fails open: if git is missing or the folder isn't a repo, it reports "not a
  repository". The status bar shows the branch. Nothing commits, branches or pushes today, and
  Epic 34 lists git as a non-goal.
- **Diffs:** `DiffBuilder` (Core) and `ReviewFileDetailControl` already render per-file diffs for
  Review.
- **Nav icons:** Material Symbols subset font (Epic 33 T1–T4). Adding an icon means adding its
  name to `nav-icons.txt`, regenerating the subset, and adding a `NavIcons` constant.

## Goals

1. At any point the user can see **where they are** in the flow, **what to do next**, and **why**
   a later step isn't available yet.
2. Every flow page has **one primary next action** in the same place, and finishing a step moves
   on to the next one without hunting through the nav.
3. Testing is its own step. It combines **automated checks** (build, tests) with the **user's
   verification** of claimed items, and ends with an explicit **decision** about what happens
   next.
4. Reworking the spec is a normal part of the loop, not a detour. Test findings carry back into
   the Spec step and into the next implementation run.
5. The flow ends in **git**: the user leaves with a commit (and optionally a pushed branch or a
   PR) that contains what the flow produced.
6. Closing the app mid-flow and reopening it **resumes** at the same step.

## Non-goals (v1)

- Destructive git operations: discard, reset, rebase, amend, force-push, deleting branches,
  resolving merge conflicts. The Git page never rewrites history or throws away work.
- A full git client (log graph, blame, stash, cherry-pick, multiple remotes UI). Explorer and the
  Terminal are still there for that.
- Running several specs' flows at once. There is one active flow per working directory: the
  active spec's.
- Parsing test-framework output into per-test results. v1 reports each check's pass/fail, exit
  code and output, with a failure excerpt.
- CI integration (waiting for remote checks on a pushed branch or PR).
- Agents that move through the flow without the user. Apply, Accept and Commit always need a
  click. Auto-advance (R2.6) only changes which page is shown.

## Requirements

### R1 — Flow steps and navigation

- **R1.1** The flow has five steps: **Folder**, **Spec**, **Implement**, **Test**, **Git**. They
  map to pages as follows:

  | Step | Page(s) |
  | --- | --- |
  | Folder | **Home** (renamed in the flow rail only; R3) |
  | Spec | **Specs** and **ToDo** (Epic 33) |
  | Implement | **Implement** (Epic 34) |
  | Test | **Test** (new, R4) |
  | Git | **Git** (new, R6) |

- **R1.2** The nav pane is split into two groups, shown in **both** interface modes:
  - **Flow:** Home, Specs, ToDo, Implement, Test, Git.
  - **Tools:** Explorer, Terminal, History.
  - Settings stays in the footer.

  The groups use a nav header (or a separator when the pane is collapsed). This replaces Epic 34
  R1.1's order.
- **R1.3** New nav icons: Test = `fact_check`, Git = `commit` (fallback `account_tree` if the
  pinned font revision lacks it). Implement = `construction` (Epic 34).
- **R1.4** Interface mode (Epic 26) keeps only two effects: the **startup page** (Home for
  Flow/Wizard, Explorer for Editor-focused) and the default for **Auto-advance** (R2.6: on for
  Flow/Wizard, off for Editor-focused). Both modes show the same nav. This answers Epic 34's open
  question 1 (see Decisions).

### R2 — Flow rail and footer (the "flow" chrome)

- **R2.1** Every Flow page shows a **flow rail** across the top. It replaces Epic 34's flow bar
  (Epic 34 R2). The rail has:
  - the five steps, each marked **done**, **current**, **upcoming** or **blocked**;
  - a **loop marker** between Test and Spec/Implement that shows the iteration ("Run 3");
  - a **context strip**: folder name · active spec name · `N of M done` · last check result
    (✓ / ✗ / —).
- **R2.2** Clicking a step goes to its page. A **blocked** step can't be clicked. Its tooltip says
  what's missing, for example "Open a folder first", "Choose a spec first", "Apply a run first".
  Going back to an earlier step is always allowed.
- **R2.3** Every Flow page shows a **flow footer** at the bottom with:
  - **Back** (left): the previous step, named ("◀ Implement");
  - **one primary button** (right): the page's next action, chosen by state (R3.4, R5.6, R4.9,
    R6.10, Epic 34 R3.4 / R4.6);
  - an optional status line in the middle: why the primary button is disabled, or what it will
    do.

  Epic 34's command-bar primary buttons move here, so the next action is always in the same
  place.
- **R2.4** The palette gets **Flow: Next Step** (`Ctrl+Alt+Right`) and **Flow: Previous Step**
  (`Ctrl+Alt+Left`). Next Step runs the footer's primary action only when that action is
  navigation. It never sends, applies, accepts, commits or pushes.
- **R2.5** Page changes between Flow pages slide in the direction of travel (forward = from the
  right). The animation is skipped when the OS "reduce motion" setting is on.
- **R2.6** **Auto-advance** (Settings ▸ Flow, default per R1.4): when a step finishes, the app
  moves to the next page and shows a short toast ("Moved to Test · Undo" goes back). The triggers
  are:
  - opening a folder → Spec;
  - applying a run → Test;
  - committing → the completion view (R6.9).

  Auto-advance never starts a run, accepts claims or commits.
- **R2.7** When the user is on a **Tools** page (or Settings) and a flow is in progress, the
  status bar shows a **flow chip**, for example "Flow: Test · run 2". Clicking it goes back to
  the current step's page.

### R3 — Folder step (Home)

- **R3.1** Home becomes the Folder step's page in both modes. It shows **Open Folder…** and the
  recent folders (the existing recent projects list).
- **R3.2** A recent folder that has a saved flow (R7) shows a **Resume** card: the spec name, the
  step and the run number ("spec-todo · Test · run 2"). **Resume** opens the folder and goes
  straight to that step's page.
- **R3.3** The current recent-runs list stays on Home, below the folders.
- **R3.4** Footer primary: **Open Folder…** with no folder open; **Continue to Spec ▶** once one
  is open. If a flow is in progress, the primary is **Resume ▶** instead.

### R4 — Spec step: decide what to do with the spec

- **R4.1** For the active spec, the Specs page shows a **"What's next?" card** with these choices,
  ordered by state, with the recommended one first:
  - **Implement remaining** (N open): goes to Implement with an Epic 34 request for every open
    item.
  - **Choose items**: goes to ToDo to select items, then **Implement Selected**.
  - **Edit spec**: opens the Epic 33 editor pane.
  - **Revise with agent**: R4.3.
  - **New spec**: the Epic 33 New Spec panel. It now also has **Draft with agent** (R4.2).
- **R4.2** **Draft with agent:** in the New Spec panel, the user describes the change in a few
  sentences. Paarde sends a **spec-authoring** prompt (preset `PresetSpecAuthorV1.txt`) that asks
  for `requirements.md`, `design.md` and `tasks.md` in the chosen template's shape, in the new spec
  folder. The proposal opens in Implement ▸ Review like any run. When the files are applied, they
  are added to the working list, `tasks.md` becomes active, and the flow goes to ToDo.
- **R4.3** **Revise with agent:** same mechanism, but the prompt contains the current spec files
  plus the **findings** (R5.4) and an optional instruction from the user. It asks for edits to
  the existing spec files only.
- **R4.4** For spec-authoring runs, Review **unchecks by default** any proposed file outside the
  spec's folder and shows a warning. Applying a spec-authoring run doesn't count as an
  implementation run (the loop counter doesn't move). It shows in the rail's timeline as
  "spec revision".
- **R4.5** When the user arrives at the Spec step from **Rework spec** (R5.5), the Specs page shows
  a **Findings** panel next to the editor: failed checks (name, excerpt), items marked Needs More
  Work and their notes, and the agent's `itemNotes`. Each finding has **Copy** and **Add as
  task** (adds a `- [ ]` item under a chosen parent in `tasks.md`).
- **R4.6** Footer primary in the Spec step: **Implement remaining ▶** when there are open items,
  **Implement selected ▶** when ToDo has a selection, and **Go to Git ▶** when the spec has no
  open items and there are changes to commit.

### R5 — Test step

The **Test** page has three parts, top to bottom: **Checks**, **Verify items**, and
**Outcome**. It's reachable once at least one run has been applied in this flow. It can also be
opened directly to run checks at any time.

**Checks**

- **R5.1** The checks are the build and test commands from Settings (`BuildTestSettingsKeys`),
  plus any extra checks for this working directory (Settings ▸ Flow ▸ **Additional checks**: a
  list of name + command, for example "Lint: `npm run lint`"). Each check row shows its name,
  command, state (pending / running / passed / failed / timed out / skipped), duration and an
  expandable output. Failed rows start expanded and show a **failure excerpt**: the last 40
  lines, plus lines containing `error`, `fail` or `exception`, deduplicated.
- **R5.2** Checks run **in order, stopping at the first failure** by default. "Keep going after
  a failure" is a per-working-directory option. **Run checks** / **Cancel** / **Re-run failed**
  are in the section header. Each check has the existing 300 s timeout, which can now be changed
  in Settings ▸ Flow.
- **R5.3** **Run checks on arrival** (Settings ▸ Flow, default on): arriving at Test right after an
  apply starts the checks. Inside the flow, this replaces both `TutorialViewModel`'s post-apply
  build/test and Epic 34 R4.4's "Build & test after apply" toggle, so the checks never run twice.
  Outside the flow (Implement used directly with no active flow request), the existing post-apply
  behaviour stays.
- **R5.3a** With no checks configured, the Checks section shows "No checks configured" with
  **Configure checks…** (Settings ▸ Flow) and **Detect** (fills them in from
  `IRunConfigurationDetector` and asks the user to confirm). Verification and the outcome still
  work without checks.

**Verify items**

- **R5.4** The verification list from Epic 34 R5 is shown **on the Test page**: the run's items
  with their "claimed by run N" / "not done by run N" badges, the pending checks, **Needs More
  Work** with its note editor, **Accept** and **Discard Claims**. It is the same view model state
  as ToDo's verify mode (ToDo keeps the badges and the This run filter), shown here filtered to
  This run. Epic 34 R5.1's banner moves here.
- **R5.4a** The **findings** for this iteration are: failed checks with their excerpts, items
  marked Needs More Work with their notes, the agent's `itemNotes`, and claimed IDs that are no
  longer in the spec. They feed R4.5, R5.5 and the next request (R5.7).

**Outcome**

- **R5.5** The **Outcome** card gives a recommendation (it never auto-selects) and three
  actions:

  | Situation | Recommended |
  | --- | --- |
  | Any check failed, or any item needs more work | **Fix & re-implement** |
  | Checks pass, all claims accepted, spec still has open items | **Next run** (Implement remaining) |
  | Checks pass, all accepted, no open items | **Continue to Git** |
  | The user marked a finding "spec problem" (R5.8), or the same item has needed more work in 2 runs in a row | **Rework spec** |

  - **Fix & re-implement** / **Next run** go to Implement with a request for the open items, their
    notes, and the failing checks' excerpts (R5.7). Epic 34's Auto-send rule applies.
  - **Rework spec** goes to the Spec step with the Findings panel (R4.5).
  - **Continue to Git** goes to Git. It's always allowed. If checks failed or claims weren't
    accepted, it asks for confirmation first ("Checks failed. Commit anyway?").
- **R5.6** The footer primary is the recommended outcome. Until claims are accepted or discarded,
  it is **Accept** (Epic 34 R5.4), so the user can't leave the step without deciding about the
  claims.
- **R5.7** Epic 34's `ImplementationRequest` gains **check failures**: name, command and a
  truncated excerpt (8 KB per check, 16 KB total). The prompt builder adds a "These checks failed
  after the previous run" section.
- **R5.8** Each finding has a **"spec problem"** toggle. It means "this is wrong or unclear in the
  spec, not in the code". Marking any finding makes Rework spec the recommendation.
- **R5.9** The Test page shows a compact **iteration timeline**: one row per run (implementation
  or spec revision) with the items requested / claimed / accepted, the check result, and the
  files applied. Clicking a row opens that run in History.

### R6 — Git step (new Git page)

**Repository state**

- **R6.1** The header shows the repo state: current branch, its upstream and ahead / behind
  counts, and a **Refresh** button. The page refreshes when it is navigated to, after each
  operation, and (debounced) when files in the working directory change.
- **R6.2** If the folder isn't a git repository, the page shows **Initialize repository**
  (`git init`, after confirmation) and nothing else. If git isn't installed, it says so and links
  to the install page. Either way, the flow can still be finished without git (R6.9).

**Changes, branch and commit**

- **R6.3** The **Changes** list groups files into **Changed by this flow** (files applied by any
  run in the flow session) and **Other changes**. Each row shows the status (M/A/D/R/?) and a
  stage checkbox. Changed-by-this-flow files start staged. Other changes start unstaged.
  - Selecting a row shows its diff (HEAD vs. working tree) with the existing diff view.
  - Staging uses `git add`; unstaging uses `git restore --staged`.
- **R6.4** **Branch:** if the current branch is the repo's default branch (`main` / `master` /
  `origin/HEAD`), the page suggests **Create branch** with a name from the pattern in Settings ▸
  Flow (default `spec/{slug}`, using Epic 33's `SpecSlug`). Creating it uses
  `git switch -c <name>`, which keeps the working-tree changes. Committing directly on the
  default branch is allowed, with a one-time inline warning.
- **R6.5** **Commit message:** a subject line (with a length hint at 72 characters) and a body.
  The message starts from a template with no LLM call: subject `<Spec title>: <first accepted
  item>` (or "+N more"), and a body listing the accepted items and the runs. **Draft with agent**
  (preset `PresetCommitMessageV1.txt`) sends the spec name, the accepted items, the findings and
  `git diff --staged --stat`, and fills in the fields. The user can edit both freely.
- **R6.6** **Commit** runs `git commit -F <temp file>` on the staged files. If hooks run, their
  output is shown. If the commit fails, the message is kept and the error is shown. After a
  successful commit, the commit's short hash and subject are shown, and Changes refreshes.

**Push and pull request**

- **R6.7** **Push**, after a confirmation dialog that names the remote and branch: `git push`, or
  `git push -u origin <branch>` if the branch has no upstream. Paarde never force-pushes. Push runs
  with `GIT_TERMINAL_PROMPT=0`. If authentication is needed, the page shows the error and suggests
  pushing from the Terminal page. Push is never automatic.
- **R6.8** **Create pull request** is shown only when `gh` is on PATH, the remote is on GitHub,
  and the branch has been pushed. Title and body are drafted like R6.5 (the body includes the spec
  path and the accepted items). It asks for confirmation, then runs `gh pr create --title …
  --body-file …`, and shows the PR URL as a link.

**Finishing**

- **R6.9** **Finish flow** (footer primary after a commit, or when there's nothing to commit / no
  repo): shows the **completion view**. It replaces Epic 34 R6.1's banner and shows: runs, items
  completed, files changed, checks result, commit hash / PR link, and elapsed time. Its actions
  are **Next spec** (Epic 34 R6.1), **Remove from working list** and **Back to Home**. The flow
  session is then archived (R7.3).
- **R6.10** Footer primary on Git, in order: **Commit** (staged changes and a message) →
  **Push** (ahead of upstream, optional) → **Finish flow**. Push and Create PR are secondary
  buttons so they're never the default.

### R7 — Flow session persistence

- **R7.1** The flow session for each working directory (active spec path, current step, run
  counter, timeline, current request, last claims / notes, findings, check results summary,
  applied file list) is **saved** through `ILocalSettingsService` under a per-directory key. It
  is restored when the folder is opened. This replaces Epic 34 R7.1 (in-memory only).
  - Pending claim checks are **not** saved. They are ToDo's unsaved edits, and the existing
    unsaved-changes prompt handles them.
  - A restored session in the Test step comes back with its claims shown as "not verified"
    (badges only).
- **R7.2** If the saved spec path no longer exists, the session is dropped. Home shows "Flow for
  `<spec>` couldn't be resumed (file missing)".
- **R7.3** Finished sessions are archived: the last 20 per working directory are kept for the
  completion view and History. They are never resumed.

## Non-functional requirements

- **NFR-1** All flow logic (step gating, outcome recommendation, findings, commit message
  template, git command building) lives in `Paarde.Core` / `Paarde.Presentation` and is
  unit-tested with fakes. No UI-framework references (existing guard test).
- **NFR-2** Git runs only through the `git` (and `gh`) CLI:
  - always with `ProcessStartInfo.ArgumentList`, never a shell string;
  - a `--` before any path arguments;
  - a timeout on every call (status 10 s, commit 60 s for hooks, push 120 s);
  - never blocks the UI thread.

  Failures come back as results with an error message, never as unhandled exceptions.
- **NFR-3** No git operation in this epic can lose work: no reset, checkout of files, clean,
  stash, amend or force. A test fails if `GitService` ever builds those arguments.
- **NFR-4** Every new control has a UIA name. Both front ends get the same UI. The flow rail and
  footer are shared controls, one per front end, and not copied per page.
- **NFR-5** Paarde writes nothing new into the user's repository except the commits the user
  makes. Session state lives in local settings, not in the working directory.

## Acceptance criteria

- **AC-1** Fresh start with a temp git repo: Home ▸ Open Folder. Auto-advance lands on Specs.
  New Spec ▸ Draft with agent (fake runner) → Review → Apply → ToDo shows the new tasks. The rail
  shows Folder ✓, Spec current.
- **AC-2** Implement remaining → Send → Apply. Auto-advance lands on Test, and the checks start
  (fake build passes, fake test fails). Outcome recommends **Fix & re-implement**. Clicking it
  opens Implement with a prompt that contains the failing test's excerpt and the open items.
- **AC-3** In run 2 everything passes and the claims are accepted. Outcome recommends **Continue
  to Git** when no items are open, or **Next run** when some are.
- **AC-4** Marking a finding "spec problem" makes **Rework spec** the recommendation. It opens
  Specs with the Findings panel. **Add as task** adds an item to `tasks.md`, and it appears in ToDo.
- **AC-5** Git page on `main`: suggests `spec/<slug>`. Create branch → the flow's files are
  staged, an unrelated dirty file is not → Commit with the template message → `git log -1`
  matches. Push asks for confirmation first. Finish flow shows the completion view.
- **AC-6** Closing the app on the Test step and reopening the folder shows the Resume card on
  Home, and Resume lands on Test with the timeline intact.
- **AC-7** On a non-repo folder, the Git page shows only Initialize repository, and Finish flow
  still works.
- **AC-8** Nav groups and order match R1.2 in both modes. **Flow: Next Step** never triggers
  send, apply, accept, commit or push.
- **AC-9** `dotnet build Paarde.slnx` and `dotnet test` pass. The WinUI smoke tests cover the
  Test and Git pages and the AC-2 path with a fake runner and fake checks.

## Proposed decisions (2026-12-05, to confirm)

1. **Test is its own page**, and verification of claimed items moves there from ToDo. ToDo keeps
   the badges. (The alternative was to keep Verify in ToDo and add only checks, but then
   "testing" would be split across two pages.)
2. **One nav for both modes**, in Flow and Tools groups. Interface mode keeps only the startup
   page and the auto-advance default (R1.4). This resolves Epic 34's open question without
   removing the setting.
3. **Flow sessions are saved** per working directory (R7), instead of Epic 34's
   session-only state, because "resume where I was" is part of feeling like a flow.
4. **Git v1 is non-destructive:** stage, commit, branch, push and an optional PR. No discard or
   history rewriting.
5. **Rework spec reuses the run pipeline.** The agent proposes spec edits through Implement ▸
   Review, the same as code, instead of a separate spec-chat surface.

## Open questions

1. Should **Create pull request** (R6.8) be in v1, or go to a follow-up? It's isolated (tasks
   T21–T22) and can be cut without affecting anything else.
2. Should **Additional checks** (R5.1) be per working directory only, or also be read from a file
   in the repo (for example `.paarde/checks.json`) so a team shares them? NFR-5 currently rules
   out the file.
3. Default for **Run checks on arrival** when the test command is slow (more than 2 minutes):
   keep it on, or switch it off automatically after the first slow run?
