# Requirements — Spec closed loop

## Status

Draft, 2026-12-17 (proposed Epic 41 in `ROADMAP.md`). Builds on the SDD workflow (`specs/sdd-workflow`,
Epic 36) and enforced code review (Epic 37). Not yet reviewed or approved.

**Goal.** Paarde already takes a spec from *requirements → design → tasks → build*. The loop stops
there: nothing shows that the built code meets the requirements, which code belongs to which
requirement, or which finished tasks a requirement change has made stale. This epic closes the loop
with four features:

1. **Quality check.** Requirements and tasks are linted before they're approved.
2. **Trace.** Each requirement links to the tasks that cover it, the files those tasks wrote, and the
   tests that name it.
3. **Change impact.** When a requirement changes after its tasks are done, the affected tasks are
   listed by ID and can be reopened.
4. **Verify & close.** At the end of the Test step, every requirement gets evidence and the spec is
   marked **Done**, with a `verification.md` record that lives in the repo.

```
 Requirements ─► Design ─► Tasks ─► Build ─► Test ─► Verify ─► Done ✓
   │ lint (R1)                │       │ trace (R2)     │ evidence (R4)
   └──── change impact (R3) ◄─┴───────┴────────────────┘
```

## Context and current state

- **`SpecGate`** (`Paarde.Core/Specs/SpecGate.cs`) gives each phase a `PhaseStatus`
  (Approved / Changed / Draft / Missing / Skipped) by comparing `SpecContentHash.ComputeFor` against
  the hash stored in `spec.json` (`SpecStatusFile`, version 1). `NeedsReview` (sdd-workflow R2.6)
  flags a whole *phase* when an upstream phase changed. Nothing finer exists: changing one
  requirement marks the whole Tasks phase for review, and done tasks stay done.
- **`RequirementIndex`** (`Traceability.cs`) parses the requirement IDs defined in headings and list
  items, keeps each ID's text (`TextOf`, added for Epic 37 T7a), and treats `AC-` and `NFR-` items as
  non-leaves. **`TraceabilityReport`** maps tasks to the IDs they reference (`_(R1.2, R3)_`) and
  reports `Covered`, `Uncovered` and `UnknownReferences`. It's computed but only shown as a coverage
  count. It never reaches code or tests.
- **Task completion.** Build prompts (`FlowPrompts`) ask the agent to report finished task IDs in
  `completedTasks`. `PromptResultStore` keeps them, and the Test step's `CompletionClaimsViewModel`
  lets the user confirm them (`IFlowSpecSource.MarkTasksDoneAsync`, with `MarkTasksOpenAsync` for
  undo).
- **Apply history.** `ApplyHistoryEntry` records a timestamp, kind and file paths. `RunSession` keeps
  the run's files, apply log and review record. Neither records which spec or task an apply was for.
- **Test step.** `TestViewModel` runs the configured checks (`Checks`, with `IsFailed`) but doesn't
  record which tests ran or relate them to requirements.
- **Templates.** `SpecTemplates` already writes an `## Acceptance criteria` section (`AC-1`, …), so
  well-formed specs have something to verify against.

## Goals

1. **Catch weak specs early.** A deterministic, offline check flags problems before Approve, while
   they're cheap to fix.
2. **Make coverage visible.** From any requirement you can see its tasks, the files they changed, and
   the tests that mention it, and the other way around.
3. **Keep done work honest.** A changed requirement reopens exactly the work it affects, not the whole
   phase.
4. **Finish specs.** A spec ends in a recorded, reviewable verdict, not in an unticked checklist.
5. **Repo-native.** Everything is plain files in the spec folder that diff well in a PR, with no
   database and no Paarde-only state that a teammate can't see.

## Non-goals

- Running the user's tests per requirement, or parsing test framework output into per-test results.
  Evidence uses the Test step's checks as a whole (R4.3).
- Code coverage measurement.
- LLM-written requirements or automatic fixes for quality findings. The lint only reports problems
  (an "Ask the agent to fix" button is a possible follow-up).
- Tracing in specs that have no IDs. Quick specs and ID-less task lists keep working as today, and
  the new panels say why they're empty.
- Multi-spec (cross-feature) traceability.

## Requirements

### R1 — Spec quality check

- **R1.1** Each phase page (Requirements, Design, Tasks) shows a **Check** panel listing findings for
  that document. It updates within 500 ms of the user stopping typing and never calls the LLM.
- **R1.2** Each finding has a severity (**Error** or **Warning**), a rule ID, a one-sentence message,
  and a line number. Clicking it moves the editor caret to that line.
- **R1.3** Rules for **requirements.md**:
  - **R1.3.1** *Error* — the same ID is defined twice.
  - **R1.3.2** *Error* — a requirement ID has no text.
  - **R1.3.3** *Warning* — a leaf requirement uses a vague term from the built-in list (for example
    "fast", "easy", "user-friendly", "appropriate", "as needed", "etc.", "and/or", "some",
    "robust"), matched as whole words and case-insensitively.
  - **R1.3.4** *Warning* — the document has requirements but no acceptance criteria (no `AC-` IDs).
  - **R1.3.5** *Warning* — a placeholder is left in: `TBD`, `TODO`, `???`, or `<…>` template text
    from `SpecTemplates`.
- **R1.4** Rules for **tasks.md**:
  - **R1.4.1** *Error* — a task references an ID that isn't defined in requirements.md (the
    `UnknownReferences` of `TraceabilityReport`).
  - **R1.4.2** *Error* — two tasks have the same ID.
  - **R1.4.3** *Warning* — a task has no requirement reference.
  - **R1.4.4** *Warning* — a leaf requirement isn't covered by any task (`Uncovered`).
- **R1.5** Rules for **design.md**: *Warning* for R1.3.5 placeholders only.
- **R1.6** Findings don't block Approve on their own. When the document has **Errors**, Approve asks
  for confirmation ("This document has 2 errors. Approve anyway?"). Warnings never prompt.
- **R1.7** A rule can be turned off for one line with an HTML comment on the same line or the line
  above: `<!-- paarde-ignore: R1.3.3 -->`. Ignored findings aren't listed, and the panel's header
  says how many were ignored.
- **R1.8** The panel header summarizes the result: "No problems found" or "2 errors · 3 warnings".
  The phase's status chip shows a small error marker when Errors exist.

### R2 — Requirement → code trace

- **R2.1** When a Build run's changes are applied while a spec is open, Paarde records a **trace
  entry** for each applied file: the spec, the task IDs the run was for (the task the prompt was built
  for plus any confirmed `completedTasks`), the file path, the lines added and removed, and the time.
- **R2.2** Trace entries are stored in `trace.json` in the spec folder, so they're committed with the
  spec. Undo of an apply removes that apply's entries. Revert all removes every entry of the session.
- **R2.3** Paarde also **scans the project** for requirement and task IDs of the open spec in source
  and test files (R2.6) and records each mention's file and line. A file is a **test file** when its
  path or project name matches the test conventions (`*.Tests` project, `test`/`tests` folder,
  `*Test(s).cs`, `*.test.*`, `*.spec.*`, `*_test.*`).
- **R2.4** The scan only matches IDs as whole tokens, with the spec's IDs as the dictionary, so `R1`
  doesn't match `R10` or `GR1`. Bare IDs like `R1` match only inside comments or string literals
  (for example test names or `[Trait]` values). A qualified mention such as `specs/<feature> R2.3`
  matches anywhere.
- **R2.5** A requirement's **trace** is its covering tasks (from `TraceabilityReport`), the files
  recorded for those tasks (R2.1), and the code and test mentions (R2.3) of the requirement or any
  of its descendants or ancestors.
- **R2.6** The scan skips files ignored by git, binary files, files over 1 MB, and the `bin`, `obj`,
  `node_modules` and `.git` folders. It runs in the background, can be cancelled, and is rerun when
  the Test step opens or the user presses **Rescan**.
- **R2.7** The Spec step gains a **Trace** view (a tab beside the phase pages, not a new
  `FlowStep`). It's a table with one row per leaf requirement: ID, text (one line), tasks (done /
  total), files, tests. A row expands to show each task, file and mention. A file or mention opens
  in the editor at its line.
- **R2.8** The Trace view can be filtered: **All**, **No tasks**, **No tests**, **Changed** (R3).
- **R2.9** When the spec has no requirement IDs, the Trace view says "Give requirements IDs (R1,
  R1.1 …) to trace them" and shows nothing else.

### R3 — Change impact on tasks

- **R3.1** When requirements.md is approved, Paarde records a **per-requirement hash** for every
  defined ID in `spec.json`: the normalized `RequirementIndex.TextOf` text, hashed with
  `SpecContentHash.Compute`.
- **R3.2** A requirement is **changed** when its current text hash differs from the recorded one. It
  is **new** when it has no recorded hash, and **removed** when a recorded ID is no longer defined.
  A change to a parent's own text changes only the parent, not its children.
- **R3.3** A done task is **affected** when it references a changed or removed requirement, or an
  ancestor or descendant of one.
- **R3.4** When the user approves a changed requirements.md, and before the approval is saved, Paarde
  shows an **Impact** dialog: the changed, new and removed IDs (each with old and new text), and the
  affected done tasks, each with a checkbox (checked by default). **Reopen N tasks and approve**
  unticks the checked tasks and approves. **Approve without reopening** approves only. **Cancel**
  does neither.
- **R3.5** New requirements with no covering task are listed in the same dialog as "Not planned yet",
  as a reminder. They aren't added to tasks.md automatically.
- **R3.6** While requirements.md has unapproved changes, the Tasks page and the Trace view mark
  affected done tasks with a **Requirement changed** chip that names the changed IDs. This
  replaces the phase-wide `NeedsReview` banner on the Tasks page when per-requirement hashes exist,
  and keeps that banner when they don't (specs approved before this feature).
- **R3.7** A reopened task gets a dated note under it in tasks.md:
  `_2026-12-17: Reopened — R2.3 changed._`, in the same style as Done notes.
- **R3.8** Reopening a task doesn't change the Tasks approval hash (ticks are ignored by
  `SpecContentHash.ComputeFor`), but the note does change it. Tasks then shows **Changed**, and
  approving it is the user's "I've re-planned" step.

### R4 — Verify & close a spec

- **R4.1** When every task is done, the Test step shows a **Verify spec** card. The card is also
  available, with a warning, while tasks are open ("3 tasks still open").
- **R4.2** Verify lists every leaf requirement and acceptance criterion with an **evidence** status:
  - **Tested** — at least one test file mentions the ID (R2.3), and the Test step's last check run
    passed after the newest trace entry for that requirement.
  - **Agent checked** — an agent verification (R4.4) judged it met.
  - **Signed off** — the user marked it met, with an optional note.
  - **Not met** — the agent or the user judged it not met, with a reason.
  - **No evidence** — none of the above.
- **R4.3** "Tested" relies on the Test step's checks passing as a whole. It isn't a per-test
  result, and the card says so ("Based on the last check run").
- **R4.4** **Ask the agent to verify** starts a separate LLM run with the requirements, the trace
  (files and mentions) and the relevant file contents. It returns, for each item without Tested
  evidence, *met / not met / unsure* with a one-sentence reason and file and line references. The
  run appears in History as a **Verify** run. Unsure counts as No evidence.
- **R4.5** Agent results are validated: unknown IDs are dropped, and references to files outside the
  project are dropped. A failed or invalid run leaves the statuses unchanged and shows the error,
  with **Try again**.
- **R4.6** The user can override any status by signing off or marking Not met, with a note. A
  user's choice always wins over the agent's.
- **R4.7** **Close spec** is enabled when no item is Not met or No evidence. With
  **Close with exceptions**, items can be left open, but each needs a note. Closing:
  - writes `verification.md` to the spec folder (R4.8);
  - records `closedAt`, the verified requirements hash, and the verdict (**Done** or **Done with
    exceptions**) in `spec.json`;
  - shows the spec as **Done ✓** in the spec list and rail.
- **R4.8** `verification.md` is human-readable Markdown: spec name, date, verdict, a table of each
  item (ID, text, evidence, detail), the check run summary (time, pass count), and the agent run's ID
  if one was used. It's regenerated on each close, not appended to.
- **R4.9** A closed spec **reopens** automatically (status back to In progress, with a "Reopened:
  requirements changed since verification" banner) when requirements.md's hash differs from the one
  recorded at close. `verification.md` is kept as the last record until the next close.
- **R4.10** Verify works without the trace (no IDs, or the scan found nothing). Then every item
  starts at No evidence and the agent and sign-off paths still work.

## Non-functional requirements

- **NFR-1** All logic lives in `Paarde.Core` / `Paarde.Presentation` and is UI-agnostic. Avalonia
  holds views only. `PresentationAssemblyReferenceTests` still passes.
- **NFR-2** The quality check runs in under 50 ms for a 2,000-line requirements document. The project
  scan handles 20,000 files in under 5 s on a warm disk and never blocks the UI thread.
- **NFR-3** New `spec.json` fields are optional. Version 1 files read without loss, and files written
  by this version still read in a Paarde without this feature (unknown fields are ignored and kept
  when rewritten).
- **NFR-4** `trace.json` and `verification.md` are deterministic: stable ordering, `\n` line
  endings, no machine-specific absolute paths (paths are relative to the project root), so they diff
  cleanly.
- **NFR-5** Each feature degrades gracefully: specs without IDs, quick specs, and projects without
  git keep working, with an explanation in place of the empty view.
- **NFR-6** All new controls have accessible names and are keyboard-reachable, and status is never
  shown by colour alone.
- **NFR-7** No new top-level `FlowStep` and no mode toggle (Epic 36 decision). Trace is a view of
  the Spec step, and Verify is a card in the Test step.

## Acceptance criteria

- **AC-1** A requirements.md with `R2` defined twice and "should be fast" in R3.1 shows one Error
  (R1.3.1) and one Warning (R1.3.3). Clicking the Error moves the caret to the second `R2`.
  Approve asks for confirmation.
- **AC-2** Adding `<!-- paarde-ignore: R1.3.3 -->` above R3.1 removes the warning, and the header
  says "1 ignored".
- **AC-3** A tasks.md task referencing `R9` (undefined) shows Error R1.4.1. A requirement with no
  task appears as Warning R1.4.4 and in Trace under **No tasks**.
- **AC-4** Build task T2 (`_(R1.2)_`) and apply 2 files. `trace.json` gains 2 entries for T2, and the
  Trace row for R1.2 shows both files. Undo the apply, and both entries are gone.
- **AC-5** A test named `R1_2_RejectsEmptyInput` in a `*.Tests` project shows under R1.2's tests. A
  string `"R10"` elsewhere doesn't count for R1.
- **AC-6** With T2 (R1.2) and T3 (R1.3) done, edit R1.2's text and approve requirements. The Impact
  dialog lists R1.2 (old and new text) and T2 only. **Reopen 1 task and approve** unticks T2 and
  adds the dated Reopened note. T3 stays done.
- **AC-7** With all tasks done, passing checks and every requirement mentioned by a test, Verify
  shows every item **Tested**. **Close spec** writes `verification.md` and the spec shows **Done ✓**.
- **AC-8** With one item at No evidence, **Close spec** is disabled with the reason shown. Signing it
  off with a note enables it.
- **AC-9** After closing, edit any requirement's text. The spec shows the Reopened banner, and the
  spec list no longer shows Done.
- **AC-10** A quick spec (no IDs): Check shows only placeholder warnings, Trace shows the R2.9
  message, and Verify lists the acceptance criteria only (or a single "Spec" item when there are none)
  and still closes through sign-off.
