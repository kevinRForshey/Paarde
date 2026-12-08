# Requirements — Spec-driven development workflow

## Status

Built in Avalonia, 2026-12-08 (Epic 36, `ROADMAP.md`); manual pass (T33) and WinUI views (W1–W4)
open. Builds on Epic 35
(`specs/guided-flow/`: flow rail, footer, Project / Spec / Build / Test / Save steps), which is
mostly built in the Avalonia front end. Where this spec and Epics 34–35 disagree, this spec wins.

**Goal:** make Paarde a development environment where following Spec-Driven Development (SDD) is
the obvious, easy path: someone opening the app for the first time can take a feature from idea to
committed, verified code without reading documentation, and always knows which phase they are in,
what to do next, and why.

```
 ① Project ──▶ ② Spec ─────────────────────────────▶ ③ Build ──▶ ④ Test ──▶ ⑤ Save
                 │                                      ▲           │
                 ├ a Requirements  (what & why)          └─ fix ─────┤
                 ├ b Design        (how)                             │
                 └ c Tasks         (steps, each → requirements)  ◀───┘ rework
                 each phase: draft → review/edit → Approve
```

## Context and current state

Confirmed by direct inspection and headless screenshots of every flow page, 2026-12-08:

- **The flow shell works.** Rail (Project → Spec → Build → Test → Save), step headline and
  instruction, one primary footer button per step, Back, Exit flow. Build prefills a prompt from
  the spec's open items; Test runs build/test commands and recommends Fix / Rework / Continue; Save
  commits on a branch and can push.
- **Spec is only a checklist.** The Spec step discovers `specs/**/*.md` and shows the selected
  file as a read-only checklist. **Draft with agent** writes a single `specs/<slug>/tasks.md` (a
  paragraph plus `## Tasks`). Nothing creates, shows, reviews or approves `requirements.md` or
  `design.md`, yet the Build prompt tells the agent to "read the spec's requirements and design
  documents in the same folder".
- **The picker is per file, not per spec.** A folder with `requirements.md`, `design.md` and
  `tasks.md` appears as three unrelated entries (`specs/x/requirements.md`, …), and picking
  `requirements.md` shows it as a (mostly empty) checklist.
- **No traceability.** Tasks don't link to requirements, so nothing shows whether every
  requirement is covered, and Test can't say which requirements were verified.
- **Manual completion.** The agent's response has no field for "which items I finished". After a
  build the Test page says "Tick them off on the Spec step", and the user has to work out which
  items are really done.
- **The flow isn't the front door.** The app opens on Explorer (Editor-focused mode is the
  default). The flow is a small **Start the flow** button. Explorer's empty state says "Pick one on
  the Prompt page", a page that no longer exists in the nav. Two interface modes duplicate the nav
  wiring (`ShellView.axaml.cs` inserts items at runtime).
- **Spec ToDo editor** (`SpecTodoViewModel`, `SpecEditor`) already edits checklists losslessly and
  is reused as the Spec step's **Edit spec** page.

## Goals

1. **SDD is the default path.** The app opens on the flow, and the flow is Requirements → Design →
   Tasks → Build → Test → Save.
2. **Every phase has a clear gate.** You can't build from tasks nobody approved, and you can always
   see what is approved, what changed since approval, and what is next.
3. **Traceability you can see.** Each task names the requirements it serves. Paarde shows coverage
   gaps before you approve tasks, and which requirements a build covered.
4. **The agent closes the loop.** The agent reports which tasks it finished. Paarde proposes those
   ticks and you confirm them, instead of hunting through the checklist.
5. **Specs stay plain files.** Everything lives in `specs/<feature>/` as Markdown plus one small
   status file, readable and editable outside Paarde and committed with the code.
6. **No dead ends.** Every empty state names its next action as a button. No text points to a page
   that doesn't exist.

## Non-goals

- A new requirements notation enforced by a parser. EARS-style acceptance criteria are suggested
  by the templates and the drafting prompt, but any Markdown is accepted.
- Multi-user review or sign-off. Approval is the local user's decision.
- WinUI views in this epic. All logic goes in `Paarde.Core` / `Paarde.Presentation`. WinUI view
  work is listed in `tasks.md` as follow-up tasks and must be built and checked on Windows.
- Changing Build / Review / apply mechanics, Test's check runner, or Save's git operations, except
  where listed below.

## Requirements

### R1 — Spec as a three-phase document set

- **R1.1** A *spec* is a folder `specs/<name>/` (or `.kiro/specs/<name>/`) holding up to three
  phase documents: `requirements.md`, `design.md`, `tasks.md`. Paarde treats the folder, not the
  file, as the unit the user picks.
- **R1.2** Spec discovery groups files by spec folder. A folder counts as a spec if it holds at
  least one phase document. Root files (`ROADMAP.md`, `TODO.md`, …) and other loose Markdown still
  appear, as single-document "task lists", so existing projects keep working.
- **R1.3** The spec picker shows each spec once, with its name and a compact phase summary
  (e.g. `Requirements ✓ · Design ✓ · Tasks 3/8`).
- **R1.4** Other Markdown files in a spec folder (notes, diagrams) are ignored by the phase model
  but are still visible in Explorer.

### R2 — Phase status and approval gates

- **R2.1** Each phase has a status: **Missing** (no file), **Draft** (file exists, not approved),
  **Approved**, or **Changed** (approved, but the file has changed since).
- **R2.2** Approval is stored in `specs/<name>/spec.json` (R7): when each phase was approved and a
  hash of its contents at that point. Comparing the hash with the file decides Approved vs Changed,
  so edits made outside Paarde are detected.
- **R2.3** Phases unlock in order. Design can be drafted only once Requirements is Approved.
  Tasks can be drafted only once Design is Approved. A locked phase says why and links to the phase
  that unlocks it.
- **R2.4** **Build is gated on approved Tasks.** The Spec step's primary button is the next gate
  action (Draft / Approve) until Tasks is Approved. Only then does it become **Build N tasks →**.
- **R2.5** Approving a phase whose upstream phase is Changed asks for confirmation first ("Design
  changed after you approved it. Approve tasks anyway?").
- **R2.6** When an approved phase changes, the phases after it are marked **Needs review**
  (still Approved, with a warning). They are not revoked automatically, and the user can
  re-approve them with one click.
- **R2.7** **Unapprove** returns a phase to Draft. It doesn't change the document.
- **R2.8** A spec created outside Paarde with no `spec.json` (like this repo's own specs) starts
  with every existing phase in Draft. No file is written until the user approves something.
- **R2.9** **Quick spec** (for a small change): the user can start a spec at Tasks, skipping
  Requirements and Design. The spec is marked `quick` in `spec.json`. Its Requirements and Design
  phases show "Skipped (quick spec)" and **Add requirements** can turn it into a full spec later.
  Traceability checks (R5) don't apply to a quick spec.

### R3 — The Spec step: phase-by-phase workspace

- **R3.1** The Spec step shows a horizontal **phase bar** (Requirements → Design → Tasks), each
  with its status icon, under the spec picker. The selected phase's document fills the main area.
- **R3.2** Opening a spec selects the first phase that isn't Approved (or Tasks, if all are
  approved).
- **R3.3** **Requirements and Design** are shown as rendered Markdown with **Edit** (an in-place
  Markdown editor with Save / Cancel) and **Revise with agent** (R4.3).
- **R3.4** **Tasks** is shown as the existing read-only checklist with progress, plus **Edit
  tasks** (the existing ToDo editor). Each task shows its requirement references as small chips
  (R5).
- **R3.5** Each phase view states, in one sentence, what this phase is for and what "good" looks
  like (e.g. Requirements: "What the feature must do and why, written so you could test it. No
  implementation details.").
- **R3.6** The step headline and footer reflect the gate, e.g. "Review the design for todo-cli." /
  primary **Approve design ✓**. After approval the primary becomes **Draft tasks with agent →**,
  and so on (R2.4).
- **R3.7** **New spec** asks for a name and a short description, then offers **Draft
  requirements with agent** (primary), **Write it myself** (opens a template) and **Quick spec**
  (R2.9).
- **R3.8** While the agent drafts or revises, the phase view shows live progress (elapsed time,
  streamed characters) and **Cancel**, and the phase bar is disabled.

### R4 — Agent drafting and revision per phase

- **R4.1** Each phase has its own drafting prompt, which includes the approved upstream documents
  in full:
  - Requirements: goal/context, numbered requirements (`R1`, `R1.1`, …) with testable acceptance
    criteria, non-goals, open questions.
  - Design: architecture and approach, components and changes, data and interfaces, error
    handling, testing strategy, risks. It references requirement IDs.
  - Tasks: a GFM checklist of small, testable tasks. Each one ends with its requirement references
    in the form `_(R1.2, R3)_`, and there's an explicit test task where it makes sense.
- **R4.2** The agent's draft is written to the phase file only after the run succeeds, and then
  shown as Draft. If the file already exists, the draft replaces it only after the user confirms
  (showing a diff), so a draft never silently overwrites edits.
- **R4.3** **Revise with agent** takes a short instruction ("split R2 into two", "add an offline
  mode"). The agent returns a revised document, shown as a diff against the current one with
  **Accept** / **Discard**.
- **R4.4** Drafting or revising doesn't count as a Build run. It doesn't create Review proposals,
  doesn't touch the Build step's prompt, and doesn't appear in History as a code change.
- **R4.5** If the agent returns no usable document, the phase view says so in plain language and
  offers **Try again** and **Write it myself**.

### R5 — Traceability

- **R5.1** Paarde extracts requirement IDs (`R<n>` and `R<n>.<m>`, also `AC-<n>` and
  `NFR-<n>`) from `requirements.md` headings and list items, and requirement references from each
  task's text (`_(R1.2, R3)_`, `(R1)`, `[R2.1]`).
- **R5.2** The Tasks phase shows a **coverage summary**: "12 of 14 requirements covered", listing
  any uncovered requirement IDs and any task references to IDs that don't exist.
- **R5.3** Approving Tasks with uncovered requirements or unknown references asks for
  confirmation and lists them. It never blocks.
- **R5.4** A reference to a parent requirement (`R2`) covers all its children (`R2.1`, `R2.2`).
- **R5.5** The Build step lists, next to the tasks being built, the requirements they cover.

### R6 — Build reports completion; Test confirms it

- **R6.1** The Build prompt gives each open task a stable short ID (its own leading ID such as
  `T3` if present, otherwise its position, e.g. `#4`). It includes the approved requirements and
  design paths (and their contents, within a size cap) and asks the agent to report finished tasks.
- **R6.2** The response schema gains an optional `completedTasks: ["T3", "#4"]` field. Unknown IDs
  are ignored. Older responses without the field still parse.
- **R6.3** After apply, the Test step shows **"The agent says it finished:"** with those tasks
  pre-checked in a confirm list, next to the check results. **Mark done** ticks the confirmed
  tasks in `tasks.md` through `SpecEditor` (a minimal, lossless edit). The user can uncheck any
  task first.
- **R6.4** Ticks are never written automatically. The user confirms them on Test, and Test's
  Continue only proceeds once the user has either confirmed or dismissed the list.
- **R6.5** If checks fail, the confirm list is still shown, with a note that failing checks
  suggest these may not really be done. Mark done is still allowed.
- **R6.6** When every task is done, Test's recommendation is **Save** and the completion view on
  Save says the spec is complete.

### R7 — `spec.json` status file

- **R7.1** `specs/<name>/spec.json`, UTF-8, pretty-printed, versioned:
  ```json
  {
    "version": 1,
    "kind": "full",
    "phases": {
      "requirements": { "approvedAt": "2026-12-08T14:03:00Z", "sha256": "…" },
      "design":       { "approvedAt": "2026-12-08T14:40:00Z", "sha256": "…" },
      "tasks":        null
    }
  }
  ```
- **R7.2** Hashing ignores line-ending differences (CRLF vs LF) and trailing whitespace at the end
  of the file, so a git checkout on another OS doesn't show "Changed".
- **R7.3** A missing, empty or unreadable `spec.json` is treated as "nothing approved" and never
  crashes the app. An unknown `version` is read as best effort and isn't overwritten unless the
  user approves or unapproves something.
- **R7.4** Writes are atomic (temp file + rename).

### R8 — The flow is the front door

- **R8.1** Paarde opens on the flow. If a project was open last time, it resumes on that
  project at the Spec step, with the last-selected spec open. Otherwise it opens on the Project
  step. Paarde saves the last-selected spec for each project folder in local settings. (Epic 35
  R7's full flow-session persistence isn't built. This is the minimal version, and Epic 35 T27
  can extend it later.)
- **R8.2** The **InterfaceMode** setting and the Editor-focused shell variant are removed. There
  is one shell: flow pages show the rail and footer, and tools pages (Explorer, Terminal, History,
  Settings, the full ToDo editor) are reached from a **Tools** menu in the rail's top-right corner.
  The menu is available from every flow step.
- **R8.3** On a tools page, a persistent **"← Back to <step>"** button returns to the flow step the
  user left, replacing **Start the flow** / **Resume**.
- **R8.4** Explorer's empty state says "No project open" with an **Open a project** button (going
  to the Project step), not a reference to the Prompt page. A sweep removes every other
  user-visible reference to pages that no longer exist (Prompt, Compose, Assistant, Review as a
  page).
- **R8.5** The Build / Run toolbar and Output dock, which are tools for running the project,
  appear only on tools pages and the Test step, not on Project / Spec / Build / Save.
- **R8.6** Existing users' saved `InterfaceMode` value is ignored, and the key is removed on first
  start.

### R9 — Clarity and guidance

- **R9.1** The Project step shows a short **"How Paarde works"** strip (the five steps and the
  three spec phases, one line each) until the user has finished their first spec. It can be
  dismissed and brought back from Tools ▸ Help.
- **R9.2** Every flow step's headline is specific to the current state and names the next action.
  Every step has a "Why this step?" tooltip/expander explaining its place in SDD, in two
  sentences or fewer.
- **R9.3** Every disabled primary button shows *why* it's disabled, as text below it (e.g. "Approve
  the design first"), not only in a tooltip.
- **R9.4** The rail shows Spec's sub-phase progress under the step (e.g. "Design · 2/3").
- **R9.5** New-spec templates (Write it myself) are the same three documents the drafting prompts
  produce, with short guidance comments, so hand-written specs follow the same shape.

### R10 — Paarde's own specs

- **R10.1** Paarde's own `specs/` folders keep working as-is (R2.8).
- **R10.2** The task checkboxes in `specs/spec-driven-flow/tasks.md` and `specs/guided-flow/tasks.md`
  are brought up to date with what's actually built, so the repo itself is an accurate SDD example.

## Non-functional requirements

- **NFR-1** All new logic (phase model, discovery grouping, `spec.json`, hashing, traceability
  parsing, completion IDs, prompt builders, gate state machine) lives in `Paarde.Core` or
  `Paarde.Presentation` with unit tests. CI coverage floors (90%) stay green.
- **NFR-2** No new NuGet dependencies.
- **NFR-3** Spec discovery stays fast on large repos: grouping happens over the existing discovery
  result. No extra filesystem walk.
- **NFR-4** Every new control has an accessible name. All actions are keyboard-reachable.
- **NFR-5** Copy follows the existing tone: short, plain sentences, no jargon beyond "spec",
  "requirement", "design", "task".

## Acceptance criteria

- **AC-1** Fresh install, empty folder: open Paarde → Project step with the "How Paarde works"
  strip → Start a new project → Spec step → New spec "todo cli" → **Draft requirements with agent**
  → review → **Approve requirements** → **Draft design** → Approve → **Draft tasks** → coverage
  shows all requirements covered → Approve → **Build 6 tasks** → run, review, apply → Test shows
  checks plus "The agent says it finished" → **Mark done** → Save → commit. At no point does the
  user need a page that isn't on the rail.
- **AC-2** Editing `requirements.md` in Explorer after approval shows Requirements as **Changed**,
  Design and Tasks as **Needs review**, and the Spec headline says so.
- **AC-3** Opening this repository shows each `specs/<name>/` once, with all phases Draft and no
  `spec.json` written.
- **AC-4** A quick spec goes from New spec to Build with one approval (Tasks).
- **AC-5** A task list referencing `R9` when only `R1`–`R8` exist shows "Unknown reference: R9" in
  the coverage summary.
- **AC-6** The app starts on the flow. Explorer, Terminal, History and Settings are reachable from
  Tools on every step, and "Back to Spec" returns to the same step.
- **AC-7** A grep of user-visible strings (XAML, `Strings`, view models) finds no reference to a
  "Prompt page", "Compose", or "Assistant" panel.

## Decisions (formerly open questions)

1. `spec.json` approvals are **committed** (team-visible): they record decisions about the spec,
   so they belong in the repo. Decided 2026-12-08.
2. A Changed Requirements phase **warns only** and does not block Build: a gate that re-blocks
   after every small edit would push users to skip approval. Decided 2026-12-08.
