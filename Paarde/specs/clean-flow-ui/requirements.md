# Requirements — Clean flow UI and spec review quizzes

## Status

Draft, 2026-12-10 (proposed Epic 38, `ROADMAP.md`). Builds on Epic 36 (`specs/sdd-workflow/`) and
Epic 37 (`specs/enforced-code-review/`). Not yet reviewed or approved. Phase A of `tasks.md` is
already built on the `avalonia-clean-ui` branch, because it was found while investigating.

**Goal:** make the Avalonia front end look as clean as the WinUI one, make the flow pages calmer,
and turn spec document review into a short multiple-choice quiz.

Decided by the user on 2026-12-10:
- **Questions stay tied to enforced review.** With Review mode **Off**, Approve works as today.
  With **Required** or **Super strict**, approving a spec phase means passing a quiz.
- **A quiz is 3 questions**, asked one at a time, all answered correctly.
- **Restyle scope:** match WinUI's chrome, plus remove clutter from the flow pages. Not a
  page-by-page redesign.

## Context and current state

From rendering every flow page headlessly and reading both front ends, 2026-12-10:

- **The Avalonia UI used a monospace font.** FluentAvaloniaTheme asks for "Segoe UI Variable". Off
  Windows, fontconfig always answers a font request with *something*, here JetBrains Mono, so
  Avalonia never fell back to the bundled Inter. WinUI gets Segoe UI Variable.
- **The Avalonia shell's dividers, step connectors, step markers and header band were invisible.**
  They used Fluent v1 brush keys (`SystemControlForegroundBaseLowBrush`,
  `SystemControlBackgroundChromeMediumLowBrush`, `SystemControlForegroundBaseMediumBrush`) that
  FluentAvaloniaTheme doesn't define. A missing `DynamicResource` fails silently, so the shapes drew
  nothing. The same thing once made popups render black (`App.axaml`, `popup-chrome`), but only that
  one use was fixed. WinUI uses `DividerStrokeColorDefaultBrush` /
  `CardBackgroundFillColorDefaultBrush`. With those keys the Avalonia rail matches WinUI.
- **The page header doesn't line up with the page.** The step label, headline and help line start
  at the window's left edge, while page content is a centred column up to 860 px wide.
- **"Why this step?" is a full Expander** under every headline, about 48 px tall.
- **The Spec step repeats itself.** For Requirements, the word "Requirements" appears in the
  headline, the phase tab, the phase card's title and the document's own `# Requirements` heading.
  The phase's purpose sentence appears twice (header help line and card). The spec picker and phase
  tabs take two rows, and "Ask the agent to change this" is another full-width Expander.
- **On the Test step the Build/Run strip sits above the step rail**, so the rail isn't the top of
  the window any more.
- **Spec review is one question** (Epic 37 R4.2), shown above the document, with a separate Approve.

## Goals

1. The Avalonia app uses a proportional UI font on every platform. Code stays monospace.
2. Every theme brush the Avalonia views use resolves, in Light and Dark, and a test keeps it so.
3. The flow chrome (rail, header, footer) looks like WinUI's: dividers, connectors, header band.
4. Each flow page reads as one column, and nothing on it says the same thing twice.
5. With enforcement on, approving a spec document means passing a 3-question quiz, presented as
   one calm card.

## Non-goals

- Changing when review is enforced, the review modes, or the repo policy (Epic 37 R1, R8).
- Quizzes for code files. Code files keep Epic 37's tick, plus one question in Super strict.
- Free-text answers.
- A page-by-page redesign of Build, Test and Save beyond what R2 and R3 list.
- WinUI changes in this epic, except the follow-up tasks (W*) the user checks on Windows. WinUI
  already has the chrome. It gets the quiz card as a follow-up.

## Requirements

### R1 — Visual foundation (Avalonia)

- **R1.1** The UI font is Segoe UI Variable (then Segoe UI) on Windows and the bundled Inter
  everywhere else. Code surfaces (editor, terminal, diffs, Markdown code, commands) stay
  monospace.
- **R1.2** No Avalonia view uses a theme brush key FluentAvaloniaTheme doesn't define. The Fluent
  v1 `SystemControl…` keys are replaced with their WinUI equivalents: divider stroke, card
  background, card stroke, flyout stroke.
- **R1.3** A render test resolves every `{DynamicResource …}` key used in `Paarde.Avalonia`'s
  `.axaml` files against the running app in Light and Dark, and fails naming each missing key and
  file. Keys a view defines itself are skipped.
- **R1.4** The flow render test can save a PNG per checkpoint (`PAARDE_RENDER_SHOTS=<folder>`), so
  the pages can be looked at on a machine with no display.

### R2 — Flow chrome

- **R2.1** The step rail, page header and footer look like WinUI's: dividers between them, connector
  lines between steps, filled markers for done and current steps, and the header on a card-coloured
  band.
- **R2.2** The page header's text sits in the same column as the page content (same left edge and
  max width), so the page reads as one column.
- **R2.3** "Why this step?" becomes a small text button at the end of the help line. It opens the
  same text in a flyout. Keyboard: reachable with Tab, opens with Enter or Space, closes with
  Escape. Its accessible name stays "Why this step?".
- **R2.4** The step rail is always the top of the window on flow pages. On the Test step the
  Build/Run strip and the Output dock move below the page header and above the footer.
- **R2.5** Spacing comes from a small set of shared values: page margin 24, card padding 20,
  between cards 16, inside cards 12. Each flow page uses the shared `flow-card` style rather than its
  own Border settings.

### R3 — Spec step

- **R3.1** The spec picker and the phase tabs share one row: picker on the left, a segmented
  Requirements / Design / Tasks control next to it, **+ New spec** on the right.
- **R3.2** The phase card has no title line of its own. The headline and the selected tab already
  name the phase. The status ("Draft – not approved yet", "Approved 10 Dec") is a small chip on the
  card's top row, next to its actions.
- **R3.3** The phase's purpose sentence shows once, as the header's help line. It is removed from
  the card.
- **R3.4** When a phase document starts with a level-1 heading that just names the phase
  ("Requirements", "Design", "Tasks", case-insensitive, optionally with " — <spec name>"), that
  heading isn't rendered on the Spec step. The file isn't changed.
- **R3.5** The card's top row has at most two visible buttons: **Edit** and **Ask for changes**.
  Unapprove and Use full spec move to a **⋯** menu.
- **R3.6** **Ask for changes** opens the instruction box in place of the Expander. The box has
  **Revise** and **Cancel**, and Escape cancels.
- **R3.7** Nothing is lost: every Spec step command available today is
  still reachable, by keyboard too.

### R4 — Spec review quiz (enforced review only)

- **R4.1** With Review mode **Off**, nothing changes: Approve approves.
- **R4.2** With **Required** or **Super strict**, approving a spec phase document needs a passed
  **quiz** of **3** multiple-choice questions about that document. This replaces the single
  question of Epic 37 R4.2. Epic 37's other question rules (R3.1, R3.5, R3.8–R3.12) still apply.
- **R4.3** The quiz is one card, the **review card**. It shows one question at a time with its 4
  options, a progress line ("Question 2 of 3") and three progress dots (answered correctly, current,
  to go).
- **R4.4** On a **correct** answer the card shows "✓ Correct" and the explanation, and **Next
  question** moves on. After the last one the card shows "Quiz passed" and the footer's primary
  button becomes **Approve <phase> ✓**.
- **R4.5** On a **wrong** answer the card shows the right answer, the explanation and **Show in
  document**, which scrolls the document to the question's lines and highlights them. **Next
  question** then brings a *different* question in its place. Correct answers so far still count.
  There's no attempt limit.
- **R4.6** Questions come from a pool of **6** per document (LLM), so a wrong answer can be replaced
  without asking the agent again. When the pool runs out, it's regenerated once (Epic 37 R3.7). The
  local fallback (Epic 37 R3.11) fills the pool the same way.
- **R4.7** If fewer than 3 distinct valid questions can be made for a short document, the quiz is as
  long as the questions available (at least 1). The card says so ("This document is short, so the
  quiz has 2 questions."). With none, the card is blocked, exactly as in Epic 37 R3.10.
- **R4.8** A passed quiz is remembered for the document's content hash. Re-approving unchanged
  content doesn't ask again (Epic 37 R4.3). Editing the document, by hand or by an accepted agent
  revision, resets the quiz.
- **R4.9** While a quiz is needed, the footer's primary button reads **Answer 3 questions to
  approve** (or the actual length) and moves focus to the review card. It never approves before the
  quiz is passed.
- **R4.10** Layout: at widths ≥ 1200 px the review card sits to the right of the document (width
  360), so both are on screen. Narrower, it sits above the document. The document stays readable
  and scrollable during the quiz.
- **R4.11** Keyboard: 1–4 picks an option, Enter submits, and Enter again goes to the next
  question. Options are radio buttons with accessible names "Option 1: <text>". Feedback is
  announced (live region).
- **R4.12** A spec document proposed by a Build (Epic 37 R4.4) uses the same quiz on the Code
  review page, in place of its single question.
- **R4.13** The review record (Epic 37 R7.1) counts every question answered and every wrong answer
  across the quiz, and notes the quiz length.

## Non-functional requirements

- **NFR-1** Review mode Off behaves exactly as before, apart from the visual changes in R1–R3.
- **NFR-2** Flow and review render tests pass with no binding errors, and R1.3's resource test
  passes.
- **NFR-3** The quiz logic lives in `Paarde.Presentation` / `Paarde.Core`, UI-agnostic and
  unit-tested with a seeded `Random`. The Avalonia view only binds.
- **NFR-4** The PR includes before/after screenshots of each flow page from R1.4.
- **NFR-5** All new controls have accessible names and work by keyboard alone.
