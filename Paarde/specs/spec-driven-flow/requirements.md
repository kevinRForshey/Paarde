# Requirements — Spec-driven flow: Specs → ToDo → Implement → Verify

## Status

Draft, 2026-12-04. Proposed as Epic 34 (`ROADMAP.md`). Not started. Depends on Epic 33
(`specs/spec-working-set/`): its Specs page, working list and the ToDo page that follows the
active spec.

**Goal:** turn the pages into one loop a user can repeat until a spec is finished:

```
Open folder ─▶ Specs (create / select) ─▶ ToDo (choose items) ─▶ Implement (prompt, run,
review, apply) ─▶ ToDo (verify: uncheck what isn't really done, note what's missing) ─▶
Implement (only what's still open) ─▶ … ─▶ every item done
```

Each page stays a separate tab. The loop connects them: each page hands the next one what it
needs and has one obvious button for the next step.

## Amended by Epic 35 (2026-12-05)

`specs/guided-flow/` (Epic 35) extends this loop into Folder → Spec → Implement → **Test** →
**Git**. Where the two specs disagree, Epic 35 wins:

| Here | Changed by Epic 35 |
| --- | --- |
| R1.1 nav order | Flow / Tools nav groups in both modes, with Test and Git pages added (35 R1.2). |
| R2 flow bar | Replaced by the flow rail and flow footer (35 R2). Primary buttons (R3.4, R4.6) move to the footer. |
| R4.4 Build & test after apply | Replaced by the Test page's checks and Run checks on arrival (35 R5.1–R5.3). |
| R4.6 "Verify in ToDo" | The next step after Apply is **Test** (35 R5). |
| R5.1 verify banner | The verify list and banner live on the Test page; ToDo keeps the badges and This run filter (35 R5.4). |
| R6.1 completion banner | Moved to the Git page's completion view (35 R6.9). |
| R7.1 session-only state | Flow sessions are saved per working directory (35 R7). |
| Non-goal "committing to git" | Covered by the Git page (35 R6). |
| Open question 1 | Answered by 35 R1.4: both modes share one nav; the mode picks the startup page and the auto-advance default. |

Tasks affected: see "Sequencing across Epics 33–35" in `specs/guided-flow/tasks.md`.

## Context and current state

Confirmed by direct inspection, 2026-12-04:

- Implementation already exists but has no tab of its own. **Compose** (`PromptViewModel`) builds
  and sends the prompt through `ILlmRunner`. **Review** (`TutorialViewModel`) shows the proposed
  files and applies them through `IApplyOrchestrationService`. Flow/Wizard mode shows them as two
  nav pages. Editor-focused mode shows them as the docked Assistant panel
  (`AssistantPanelViewModel`, Compose / Review sub-tabs) beside Explorer. All are singletons.
- The model replies with one JSON object (`ClaudeJsonResponse`: `responseType`, `answer`,
  `tutorial`, `files`), as described in `Paarde.Core/Prompts/TutorialInstructionPromptV1.txt`.
  Presets (`PresetFeatureV1.txt` etc.) and depth templates are layered on top. The reply has no
  field for saying which tasks were finished.
- `PromptLaunchRequest(PromptText, WorkingDirectoryPath, AutoRun)` already lets another page
  prefill Compose and optionally run it (History uses it for Re-run / Fork).
- `IRunSessionStore` records every run, and `IBuildTestRunner` can build and test after an
  apply.
- ToDo items are Markdown checkboxes, so they're either done or not. `SpecItem.Key` identifies
  an item within a parse.

## Goals

1. Anyone can go from an empty folder to a finished spec without having to know which page comes
   next.
2. The agent works only on what the user picked, or on what's still open, and gets the spec as
   context.
3. The user, not the agent, decides when an item is done. The agent's claims are only
   suggestions to confirm.
4. Items that are partly done carry the user's note into the next run.

## Non-goals (v1)

- Running items in parallel, or with several agents at once.
- Committing to git, opening PRs, or branching for each run.
- Agents that run on their own without the user reviewing and applying (a later "autopilot"
  epic).
- Done / not-done states other than Markdown checkboxes. "Partly done" is stored as an unchecked
  item plus a note (R5.3), not as a third state.

## Requirements

### R1 — Implement tab

- **R1.1** A new **Implement** nav item (Material symbol `construction`) sits right after
  **ToDo** in both interface modes. Order:
  - Flow/Wizard: Home, Explorer, Specs, ToDo, **Implement**, Terminal, History, Settings.
  - Editor-focused: Explorer, Specs, ToDo, **Implement**, Terminal, History, Settings.
- **R1.2** Implement is a full page with **Compose** and **Review** sub-tabs **in both modes**.
  It reuses the existing `PromptViewModel` and `TutorialViewModel`, the existing
  `ComposePanelControl` and `ReviewPanelControl`, and `ReviewFileDetailControl` for each file's
  diff. The separate Compose and Review nav items are removed. Their content is unchanged.
- **R1.3** The docked Assistant panel beside Explorer's editor (Epic 25) is **removed** in
  Editor-focused mode, along with Explorer's **Assistant** toolbar button and its splitter and
  width setting. Implement is the only place prompts are sent and reviewed.
  - When a run finishes, Review on the Implement page opens automatically. Today the docked panel
    switches to Review instead.
  - Proposed files still open as Explorer tabs with inline diffs (Epic 13, Epic 25), so
    **Open in Explorer** from Review lands on a tab that already shows the change.
- **R1.4** The command palette's **Go to Compose** / **Go to Review** (if present) become
  **Go to Implement** / **Implement: Review**. Shortcuts that showed or focused the docked panel
  now go to Implement.
- **R1.5** With Home being the only remaining difference, the interface-mode setting (Epic 26) has
  little left to switch. Whether to keep it is decided separately, outside this epic.

### R2 — Flow bar

- **R2.1** Specs, ToDo and Implement each show a slim **flow bar** at the top with these steps:
  **Folder → Spec → ToDo → Implement → Verify**. The current step is highlighted, finished steps
  are ticked, and each step can be clicked to go to its page.
- **R2.2** The bar shows the active spec's progress (`N of M done`) and the run number
  ("Run 3").
- **R2.3** Each page has one **primary next-step button** in its command bar, chosen by state
  (R3.4, R4.6, R5.6).
- **R2.4** With no working directory, every step after Folder is disabled. The Folder step (and
  the Specs empty state) offer **Open Folder…**.

### R3 — From ToDo to Implement

- **R3.1** ToDo gets **Implement Selected** for the selected item and its open descendants, and
  **Implement Remaining** for every open item in the active spec.
- **R3.2** Either button builds an **implementation request**:
  - the spec path;
  - the chosen open items, each with an item ID, its ancestor path (Epic ▸ Feature ▸ …) and any
    note (R5.3);
  - the sibling spec files as context (`requirements.md`, `design.md` next to `tasks.md`), up to
    the existing context-size limit.
- **R3.3** The request opens Implement on Compose with the prompt filled in from a new
  **Implement spec items** preset. A small "Implementing 5 items from `specs/x/tasks.md`" chip
  above the prompt lists the items, and items can be taken out of the run there.
- **R3.3a** **Run 1 of a spec always waits** for the user to press Send. The user can review and
  edit the prompt first.
- **R3.3b** From **run 2 onwards**, an **Auto-send follow-up runs** toggle (on the Implement page
  next to Send, and in the Verify banner) lets **Implement Remaining** send the prompt straight
  away.
  - Default is off. The setting is saved per working directory.
  - Auto-send only skips pressing Send. Review / Apply and Verify / Accept still need the user,
    as before.
  - While an auto-sent run is in progress, Compose shows the prompt that was sent. **Cancel**
    stops it, as for any run.
- **R3.4** Primary button on ToDo: **Implement Remaining** while items are open, **Done** (R6)
  when none are.

### R4 — Implement: run, review, apply

- **R4.1** The preset tells the agent to work only on the listed items, to follow the spec, and
  to add `"completedItems": ["<id>", …]` to its JSON reply listing the items it believes it
  finished. It may add `"itemNotes": { "<id>": "<what's left>" }` for items it only partly did.
- **R4.2** `completedItems` / `itemNotes` are parsed but not trusted. IDs that weren't in the
  request are ignored, and a missing field means "claims nothing".
- **R4.3** Review is unchanged: the user picks, edits and applies files as today.
- **R4.4** After an apply, if **Build & test after apply** is on (new toggle on Implement, off by
  default, remembered per working directory), `IBuildTestRunner` runs and its pass/fail result
  goes into the Verify banner (R5.1).
- **R4.5** A run that is cancelled, or ends with nothing applied, doesn't move to Verify. The
  request stays loaded so the user can retry.
- **R4.6** Primary button on Implement: **Send** before a run, **Apply** in Review, and
  **Verify in ToDo** after an apply.

### R5 — Verify in ToDo

- **R5.1** **Verify in ToDo** goes to ToDo with a **Verify** banner, for example: "Run 3 applied
  6 files. The agent says 4 of 5 items are done. Check each one; uncheck anything that isn't
  fully done." The banner also shows the build/test result if R4.4 ran.
- **R5.2** Items listed in `completedItems` are checked as **pending** changes, not saved, and
  marked with a "claimed by run 3" badge. Requested items the agent didn't claim stay open and are
  marked "not done by run 3". The checklist filter switches to **This run** (new filter: only the
  items from the request) until the user clears it.
- **R5.3** **Needs More Work** (context menu and toolbar, `Ctrl+Shift+N`) on an item unchecks it
  and opens the inline editor to add a note, which is saved as a child task-list line
  `- [ ] Note: <text>`. If the agent gave an `itemNotes` entry for the item, it is prefilled. The
  note goes into the next request (R3.2) and is checked off along with its parent.
- **R5.4** **Accept** saves the spec (the usual ToDo save, conflict-checked) and clears the run
  badges. **Discard Claims** drops the pending checks from the run and leaves everything as it was.
- **R5.5** Leaving ToDo with unaccepted claims uses ToDo's existing unsaved-changes prompt.
- **R5.6** Primary button after Accept: **Implement Remaining** if items are still open,
  **Done** otherwise.

### R6 — Finishing

- **R6.1** When every item in the active spec is done, ToDo shows a completion banner: the number
  of runs, files changed and elapsed time. It has **Next Spec** (activates the next working-list
  entry with open items) and **Remove from Working List**.
- **R6.2** The working-list row for a finished spec shows a ✓ badge on the Specs page.

### R7 — Flow state

- **R7.1** A `SpecFlowSession` per active spec keeps the run number, the current request, and the
  last run's claims and notes. Like the working list, it lasts for one app session only (Epic 33
  R3.1) and is not saved.
- **R7.2** Switching the active spec keeps each spec's flow state, so switching back resumes it.
- **R7.3** History rows for runs made from the flow show the spec file name and run number.
- **R7.4** From the second run on, the prompt says what changed since the previous run: items the
  user unchecked, and their notes. That way the agent knows it is fixing earlier work rather
  than starting over.

## Non-functional requirements

- **NFR-1** Flow logic lives in `Paarde.Presentation` / `Paarde.Core` and is unit-tested with
  fakes. There are no UI-framework references (guard test).
- **NFR-2** Item IDs in a request stay stable while the user edits the spec between runs. The
  claim mapping tolerates added or removed items: a claimed ID whose item no longer exists is
  reported in the banner as "item no longer in spec".
- **NFR-3** Adding `completedItems` / `itemNotes` doesn't break replies to the other presets.
  Both fields are optional, and the response validator ignores them unless the request came from
  the flow.
- **NFR-4** Every new control has a UIA name, and both front ends get the same UI.

## Acceptance criteria

- **AC-1** Starting from no working directory: Open Folder → New Spec (Task list) with three tasks
  → Implement Remaining → Send → Apply → Verify in ToDo. The claimed items are checked as pending
  with badges, and the flow bar shows Verify.
- **AC-2** Unchecking one claimed item with Needs More Work ("missing tests") and clicking Accept
  saves the spec with that item open and a `Note: missing tests` child. Implement Remaining then
  builds a request with only that item and its note, and the prompt mentions the previous run.
- **AC-3** When the agent claims an ID it wasn't given, the ID is ignored. When the reply has no
  `completedItems`, nothing is checked and every item shows "not done by run N".
- **AC-4** With every item accepted, the completion banner appears and **Next Spec** activates the
  next working-list entry that has open items.
- **AC-5** The nav order matches R1.1 in both modes. Implement is the same full page in both
  modes, and Explorer no longer has a docked Assistant panel or an Assistant button.
- **AC-5a** Run 1 waits for Send. With Auto-send on, Implement Remaining after an Accept starts run
  2 without a click. With it off, run 2 waits too.
- **AC-6** `dotnet build Paarde.slnx` and `dotnet test` pass. The WinUI smoke tests cover
  Implement in both modes and the AC-1 flow with a fake runner.

## Decisions (2026-12-04)

1. **Implement page:** Implement is a full page in both modes, and the docked Assistant panel is
   removed (R1.2, R1.3).
2. **Auto-send:** the first run always waits for Send. Runs 2 and later can send automatically
   with an opt-in toggle (R3.3a, R3.3b).
3. **Item IDs:** the spec's own task IDs (`T7`) are used when an item has one, and `i1…iN` are
   generated otherwise (design "Item IDs").

## Open questions

1. **Interface mode:** once the dock is gone, the two modes differ only by the Home tab (R1.5).
   Keep the setting, or remove it and always show Home?
