# Requirements — Enforced code review

## Status

Draft, 2026-12-09 (proposed Epic 37, `ROADMAP.md`); open questions resolved the same day. Builds on Epic 36 (`specs/sdd-workflow/`):
the Spec step's Requirements → Design → Tasks approval gates and the Build step's Review → Apply
phase. Not yet reviewed or approved.

**Goal:** let a user make Paarde *enforce* that they actually read what the agent wrote before it
reaches disk. With enforcement on, every file the agent proposes must be ticked off as reviewed,
one by one, before **Apply** unlocks. A stricter mode also asks a random question about each file,
and the file only counts as reviewed once the user answers correctly. Spec documents are always
quizzed whenever enforcement is on, because they are the source of truth everything else is built
from. A repository can set a minimum mode for everyone who opens it.

```
 Settings ▸ Code review:   Off  │  Required  │  Super strict     (repo policy can set a minimum)

                     Spec approval         Build ▸ Review (normal)     Build ▸ Review (large change)
 Off                 Approve               Apply                       Apply
 Required            question + Approve    ☐ each file → Apply         ☐ each file + question per spec doc → Apply
 Super strict        question + Approve    ☐ + question each file      question per spec doc → Apply
```

## Context and current state

From reading the code, 2026-12-09:

- **Every agent write goes through Paarde.** The Claude CLI runs with read-only tools
  (`ClaudeCliRunner`: `--allowedTools Read Grep Glob`), and the Anthropic API runner can't touch
  disk. Code reaches disk in only three ways:
  1. **Apply N changes** on the Build step (`TutorialViewModel.ApplySelectedAsync` →
     `IApplyOrchestrationService.ApplySelected`).
  2. **Apply this change** on a single tutorial step (`TutorialStepViewModel`, writes the whole
     file through `IFileChangeApplyService`).
  3. Spec drafts and revisions on the Spec step (`SpecDraftRunner` / `SpecPhaseViewModel`). These
     are written as **Draft**, and nothing is built from them until the phase is **Approved**
     (`SpecWorkspaceViewModel.ApproveAsync`).
- So a gate in front of (1) and (2), plus a gate in front of Approve for (3), covers every path.
- **Review today is optional.** The Build step's Review phase lists the proposed files, and Apply
  is enabled as soon as there is a change. Nothing records whether the user opened a file.
- Users can already deselect hunks, edit a proposed file before applying, ask to **Refine** a file,
  and **Send build/test errors** back, which merges corrected files into the same list. All of
  these can change a file *after* it was looked at.

## Goals

1. **Opt-in enforcement.** One setting turns enforced review on. Off keeps today's behaviour
   exactly.
2. **Per-file accountability.** With enforcement on, Apply stays locked until every proposed file
   has been opened and individually ticked as reviewed.
3. **Proof of understanding (Super strict).** Each file needs a correct answer to a randomly chosen
   question about its change before it can be ticked.
4. **Specs are always checked.** Whenever enforcement is on, approving a spec phase document needs
   a correct answer to a question about that document.
5. **Large changes stay workable.** In Super strict mode, above a size threshold, per-file questions
   aren't required. Instead the user must answer questions about the spec documents that drove the
   change. In Required mode, large changes still need every file ticked, plus the spec questions.
6. **No silent bypass.** Nothing reaches disk unreviewed while enforcement is on, including
   per-step apply, edits made after ticking, Refine, and error-fix merges.
7. **Team policy.** A repository can commit a policy file that sets the minimum review mode for
   everyone who opens it in Paarde.

## Non-goals

- **Not an anti-cheating system.** Enforcement protects people from themselves and builds a habit.
  It isn't a security boundary: the answer key lives in local memory, and someone determined can
  edit the repo's policy file or turn the setting off.
- Multi-user or remote review (PR reviews, sign-off by someone else).
- Free-text answers of any kind. Every question is multiple choice and graded locally.
- Keeping review progress across an app restart mid-review. That needs proposal persistence that
  doesn't exist yet. Decided out of scope 2026-12-09.
- Reviewing changes the user typed by hand in Explorer. Only agent-proposed content is gated.
- WinUI views in this epic. Logic goes in `Paarde.Core` / `Paarde.Presentation`. WinUI views are
  follow-up tasks, built and checked on Windows (same split as Epic 36).

## Requirements

### R1 — Setting

- **R1.1** Settings gains a **Code review** section with a **Review mode** choice: **Off**
  (default), **Required**, **Super strict**. Each option has a one-sentence description.
- **R1.2** The section also has **Large change threshold**: a file count (default **20**) and a
  changed-line count (default **1,000**, lines added plus removed). A change set is *large* when it
  exceeds either one. Both accept whole numbers ≥ 1.
- **R1.3** Settings are stored in local settings (`CodeReviewSettingsKeys`) and take effect
  immediately. A review already in progress re-evaluates its gate when the mode changes.
- **R1.4** Turning enforcement **down** (Super strict → Required, or anything → Off) asks for
  confirmation ("Turn off enforced review? Changes will apply without being reviewed."). Turning it
  up doesn't.
- **R1.5** While enforcement is on, the Build step and the Spec step show a small badge
  ("Review enforced · Super strict") that links to the setting.
- **R1.6** When the open project has a review policy (R8), the effective settings are the stricter
  of the local setting and the policy, and Settings shows which options the policy locks (R8.3).

### R2 — The Code review page

- **R2.1** With enforcement on, the Build step's **Review** phase shows the **Code review** page
  instead of the plain change list. It's a sub-state of the Build step, not a new `FlowStep`
  (ADR 0005, Epic 36 decision).
- **R2.2** The page lists every proposed file that has at least one selected hunk. Each row shows
  path, change size (+/−), kind (code or spec document) and review status: **Not reviewed**,
  **Question**, **Reviewed ✓**, or **Changed since review**.
- **R2.3** Selecting a file shows its diff (the same diff view and hunk selection as today) and,
  below it, the file's **review panel**: the "I have reviewed this file" checkbox and, when a
  question is required, the question.
- **R2.4** The checkbox lives only in the file's own review panel, so a file is ticked with its diff
  on screen. The list rows have no checkbox. Ticking is enough: there's no scroll-to-end or
  minimum-time check (decided 2026-12-09). When a question must be answered first, the checkbox is
  disabled and the reason shows as text under it (Epic 36 R9.3 pattern).
- **R2.5** A header shows progress ("5 of 8 files reviewed"), and **Next unreviewed** moves to the
  next file needing attention.
- **R2.6** The footer's primary button stays **Apply N changes**, disabled with the reason shown
  ("Review 3 more files first") until the gate (R5) is satisfied.
- **R2.7** Deselecting every hunk in a file removes it from the review list. It won't be written,
  so it doesn't need review.
- **R2.8** All controls have accessible names and are keyboard-reachable. The checkbox toggles with
  Space, and answer options can be picked with 1–4.

### R3 — Questions

- **R3.1** A question is multiple choice with 4 options and exactly one correct answer. It comes
  with a short explanation and the line range it's about.
- **R3.2** Questions are generated by the configured LLM runner in a **separate** run, not the run
  that wrote the code. It gets the file's final selected content and its diff, and returns a
  **pool of 3 questions per file** in one structured response.
- **R3.3** Question generation starts in the background as soon as a Build run's proposals are
  parsed (when the mode needs questions), so questions are usually ready when the user reaches the
  file. Files show "Preparing question…" until theirs are ready.
- **R3.4** Paarde chooses **one question at random** from the file's pool and shuffles its options.
  The chosen question is fixed until it's answered or the file's content changes.
- **R3.5** Questions must be about the change's *behaviour or intent*, not trivia: what a function
  now returns, which case is handled, why a check was added, what the requirement asks for. The
  generation prompt says this and forbids questions about line numbers, formatting or naming
  alone.
- **R3.6** A **correct** answer marks the question passed and enables the checkbox. Paarde shows the
  explanation briefly either way.
- **R3.7** A **wrong** answer shows the correct answer and explanation, highlights the line range,
  and draws a **different** question from the pool (or regenerates the pool once it's used up).
  The checkbox stays disabled. There is no lockout or limit on attempts.
- **R3.8** Generated questions are validated: 4 distinct non-empty options, a correct index in
  range, a line range inside the file. Invalid questions are dropped. If a file ends up with none,
  it's treated as a generation failure (R3.9).
- **R3.9** If LLM question generation fails (runner error, timeout, no valid questions), Paarde
  falls back to **local questions** (R3.11) built from the file itself, with no LLM call. The panel
  says "Couldn't generate a question, so here's one from the change itself." and still offers
  **Try again** for an LLM question.
- **R3.10** If no local question can be built either (R3.11's minimums aren't met), the file stays
  **blocked**: the checkbox is disabled, the panel explains why, and **Try again** is the only
  action. Apply stays locked until a question is answered. There is no ungraded fallback (decided
  2026-12-09).
- **R3.11** **Local questions** are multiple choice, 4 options, built deterministically from the
  file and its diff, with distractors and order randomized (R3.4):
  - *Code file:* "Which of these lines does this change add?" (correct: a selected added line;
    distractors: removed or unchanged lines from the same file), or "…remove?" when the change
    removes lines. A new file uses "Which of these lines is in this new file?" with distractors
    from other files in the change set.
  - *Requirements:* "Which requirement says: '<text>'?" (options: requirement IDs), or "What does
    R2.3 say?" (options: requirement texts).
  - *Tasks:* "Which requirement does task T5 cover?" for tasks with references, otherwise "Which of
    these is a task in this list?"
  - *Design and other Markdown:* "Which section contains: '<sentence>'?" (options: the document's
    headings).
  - A candidate line or sentence must have at least 12 non-whitespace characters and not be only
    punctuation or braces. All 4 options must be distinct after trimming. Each kind needs enough
    material for 1 correct answer and 3 distractors, or it's skipped.
- **R3.12** Question generation doesn't count as a Build run. It doesn't change proposals, the Build
  prompt or History's code-change list (Epic 36 R4.4 pattern). Question runs aren't History sessions:
  they're counted in the applied run's review record (`QuestionRuns`), so usage stays visible.
  _(2026-12-09: changed from a separate `ReviewQuestions` run kind while building; see T11.)_

### R4 — Spec documents are always quizzed

- **R4.1** A **spec document** is a phase document of a spec folder as `SpecFolderDiscovery` defines
  it (`requirements.md`, `design.md`, `tasks.md` under `specs/<name>/` or `.kiro/specs/<name>/`), or
  the single-document task list a Build was started from.
- **R4.2** With enforcement on (Required **or** Super strict), **Approve** on the Spec step first
  asks one question about that phase document. Approve unlocks only after a correct answer. The
  question rules in R3 apply (pool, random choice, wrong-answer handling, fallback).
- **R4.3** Re-approving a phase whose document hasn't changed since its last passed question
  doesn't ask again. If the document changed, it does.
- **R4.4** If a Build proposes changes to a spec document, that file always needs both the checkbox
  and a correct answer, in every enforced mode and at any change size.

### R5 — The review gate

- **R5.1** Mode **Off**: no gate. Today's behaviour.
- **R5.2** Mode **Required**, normal-size change: every code file needs the checkbox ticked. Spec
  documents need the checkbox and a correct answer (R4.4).
- **R5.3** Mode **Super strict**, normal-size change: every file needs a correct answer, then the
  checkbox ticked.
- **R5.4** **Large change** (R1.2), with a spec active: the user must answer **one question for
  each spec document** of the spec being built: requirements, design and tasks for a full spec,
  tasks only for a quick spec, the document itself for a single-document task list. The page shows
  these as **Spec check** rows at the top of the list. Spec documents in the change set itself
  still follow R4.4. Then:
  - **Super strict:** code files *don't* need to be reviewed. Their checkboxes still work, and
    progress shows them as optional.
  - **Required:** every code file still needs its checkbox ticked, as for a normal-size change
    (decided 2026-12-09).
- **R5.5** In either mode, a large change built with **no spec** (no spec selected and no spec document involved)
  falls back to normal-size rules, so enforcement can't be dodged by building without a spec. The
  page says why ("No spec to check against, so every file needs review").
- **R5.6** The change set's size is measured from the **selected** hunks at gate time. Deselecting
  hunks can move a large change under the threshold, and the page explains when the rules switch.
- **R5.7** **Apply this change** on a single tutorial step is disabled with the reason shown until
  that file meets the gate. The gate is per file, so one reviewed file can be applied before the
  others.
- **R5.8** Apply re-checks the gate in `Paarde.Presentation`, not only in the view, so a command
  invoked any other way (palette, keyboard shortcut) can't bypass it.

### R6 — Review invalidation

- **R6.1** A file's review is tied to a hash of its **selected content** at the moment it was
  ticked. If that content changes (user edit, hunk selection change, Refine, error-fix merge), the
  file becomes **Changed since review**, its checkbox clears, and in Super strict mode its passed
  question is discarded and a new one is drawn from a fresh pool.
- **R6.2** A file added to the list later (error-fix merge, Refine adding a file) arrives as
  **Not reviewed**.
- **R6.3** Spec check rows (R5.4) are invalidated when the spec document they're about changes on
  disk.
- **R6.4** Review state lasts for the current proposal set. Starting a new Build run starts a new
  review. Review state isn't kept across app restarts (non-goal).

### R7 — Record

- **R7.1** Each apply records a **review record** on the run's `RunSession`: effective mode, whether
  it came from the repo policy, whether the change was large, and per file the status at apply
  time, the number of questions answered, the number of wrong answers, and whether the passing
  question was LLM-generated or local.
- **R7.2** History shows a one-line summary per run ("Reviewed 8/8 · Super strict · 2 retries").
- **R7.3** Settings has **Add review trailer to commits** (default off). When on, the Save step's
  commit message ends with `Paarde-Review: <mode>, <n> files reviewed, <m> questions`. A repo
  policy can switch this on (R8.2).

### R8 — Repository review policy

- **R8.1** A project can commit `.paarde/review-policy.json`:
  ```json
  {"version":1,"minimumMode":"required","largeFileThreshold":20,"largeLineThreshold":1000,"commitTrailer":true}
  ```
  Every field except `version` is optional.
- **R8.2** The policy sets a **floor**. Effective mode = the stricter of local and `minimumMode`.
  Effective thresholds = the *lower* of local and policy (a lower threshold makes fewer changes
  large, so it's stricter). `commitTrailer: true` forces the trailer on.
- **R8.3** In Settings, options the policy rules out are disabled, with the reason shown under the
  group ("This project requires at least Required review (.paarde/review-policy.json)."). A local
  setting stricter than the policy still works.
- **R8.4** The enforcement badge (R1.5) says when the mode comes from the policy ("Review enforced
  by project · Required").
- **R8.5** The policy is read when a project opens and re-read when the file changes on disk (same
  debounced watcher as `spec.json`). A review in progress re-plans when it changes.
- **R8.6** A missing file means no policy. A malformed file or unknown `minimumMode` is treated as
  `required` (fail closed), with a warning InfoBar on the Build and Spec steps naming the file and
  the problem. An unknown `version` is read best effort. Paarde writes this file only from R8.7.
- **R8.7** Settings ▸ Code review has **Create project policy from my settings**, which writes
  `.paarde/review-policy.json` from the current local settings after confirming, so a team lead can
  commit it. This is the only place Paarde writes the file.

## Non-functional requirements

- **NFR-1** All gate, invalidation, sizing, question-parsing, validation and random-selection logic
  lives in `Paarde.Core` / `Paarde.Presentation` with unit tests. Coverage floors (90%) stay green.
- **NFR-2** Random selection takes an injectable `Random` (or seed) so tests are deterministic.
- **NFR-3** No new NuGet dependencies.
- **NFR-4** With mode Off, nothing new runs: no question generation, no extra runner calls, no
  change in apply latency.
- **NFR-5** Question generation for a normal-size change (≤ 20 files) is a single runner call where
  the prompt fits (files are batched to keep each call under the same 60 KB cap as `SpecPrompts`).
- **NFR-6** Copy follows the existing tone: short plain sentences. The page never says "quiz" or
  "test" (Test is a flow step), only "question" and "review".

## Acceptance criteria

- **AC-1** Mode Off: build, Review, Apply behaves exactly as before, and no `ReviewQuestions` run
  appears in History.
- **AC-2** Mode Required, a 3-file change: Apply is disabled showing "Review 3 more files first".
  After ticking each file in its review panel, Apply applies them.
- **AC-3** Mode Required: tick a file, then edit one line of it in the review editor. It shows
  **Changed since review**, its checkbox is clear, and Apply is disabled again.
- **AC-4** Mode Super strict, a 2-file change: each file shows a question. A wrong answer shows the
  explanation and a different question. A correct answer enables the checkbox. Apply unlocks after
  both are ticked.
- **AC-5** Mode Required, approving Requirements on the Spec step asks a question about
  `requirements.md` first. A wrong answer keeps Approve locked.
- **AC-6** Mode Super strict, a 30-file change built from a full spec: the page shows three Spec
  check rows (requirements, design, tasks) and marks all 30 code files optional. Answering the
  three questions unlocks Apply.
- **AC-7** The same 30-file change with no spec selected requires all 30 files (R5.5).
- **AC-7b** Mode Required, the same 30-file change built from a full spec: three Spec check rows
  *and* all 30 code files need ticking before Apply unlocks.
- **AC-8** A Build that edits `specs/x/tasks.md` in a large change still needs a checkbox and a
  correct answer for that file.
- **AC-9** Mode Super strict with the LLM runner failing: each file shows a local question ("Which
  of these lines does this change add?"), and a correct answer lets it be ticked. A file too small
  for any local question (e.g. a one-line `}` change) stays blocked with only Try again, and Apply
  stays locked.
- **AC-10** With enforcement on, the single-step **Apply this change** is disabled for an
  unreviewed file and enabled once that file is reviewed.
- **AC-11** A project with `.paarde/review-policy.json` `{"version":1,"minimumMode":"superStrict"}`
  and local mode Off: the review page runs in Super strict, Settings shows Off and Required
  disabled with the reason, and the badge says "Review enforced by project".
- **AC-12** A malformed policy file: Required is enforced and a warning names the file.

## Decisions (formerly open questions)

1. **Repository policy is in scope** (R8). A committed `.paarde/review-policy.json` sets a
   minimum that local settings can make stricter but not weaker. Decided 2026-12-09.
2. **Required mode keeps per-file ticks on large changes.** Only Super strict trades per-file
   questions for spec questions (R5.4). Decided 2026-12-09.
3. **Review progress isn't persisted** across restarts (non-goal). Decided 2026-12-09.
4. **No ungraded fallback.** When LLM questions can't be generated, Paarde uses local
   multiple-choice questions built from the change (R3.11). If none can be built, the file stays
   blocked until a question can be generated (R3.9, R3.10). Decided 2026-12-09.
5. **The tick is enough.** There's no scroll-to-end or minimum-time check (R2.4). Decided
   2026-12-09.
