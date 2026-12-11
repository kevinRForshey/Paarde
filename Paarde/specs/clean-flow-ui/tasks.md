# Implementation tasks — Clean flow UI and spec review quizzes

Implements `requirements.md` using `design.md` (proposed Epic 38). Each task ends with the
requirements it covers. Each phase leaves the app building and tested. Review mode Off behaves as
before after every phase.

## Phase A — Visual foundation

- [x] T1 Inter as the UI font off Windows, Segoe on Windows (`App.axaml`). _(R1.1)_
      _2026-12-10: Built on `avalonia-clean-ui`._
- [x] T2 Replace the Fluent v1 `SystemControl…` brushes in `ShellView`, `PromptView`,
      `ComposePanelControl`, `SettingsView` and `App.axaml`. _(R1.2, R2.1)_
      _2026-12-10: Built. Rail dividers, connectors, markers and header band now render._
- [x] T3 `ThemeResourceTests`: every `DynamicResource` key resolves in Light and Dark. _(R1.3)_
      _2026-12-10: Built. Checked that it fails on the old keys._
- [x] T4 `PAARDE_RENDER_SHOTS` screenshots from the flow render test. _(R1.4)_
      _2026-12-10: Built._

## Phase B — Flow chrome

- [x] T5 `Styles/Flow.axaml`: shared spacing resources, `flow-card`, `flow-page`, `muted`. Move the
      rail, header and footer styles out of `ShellView`. _(R2.1, R2.5)_
      _2026-12-10: Done. The shared card keeps its existing class name `card` (and `chip`,
      `taskid`), so the five copies in the pages were deleted rather than renamed._
- [x] T6 Header text in the content column. _(R2.2)_
      _2026-12-10: Done._
- [x] T7 "Why this step?" as a text button with a flyout. Update the render checkpoint. _(R2.3)_
      _2026-12-10: Done. New `Button.link` style in `Flow.axaml`._
- [x] T8 Move the Build/Run strip and Output dock below the header on flow pages. _(R2.4)_
      _2026-12-10: Done. The shell grid is now `*,Auto` (page, status bar)._
- [x] T9 Project, Build, Test and Save pages use `flow-page` / `flow-card`. _(R2.5)_
      _2026-12-10: Done. The Spec page too (it was 900 wide, now 860 like the header)._

## Phase C — Spec step

- [x] T10 `SpecPhaseHeading.IsRedundant` in Core, with tests. `DisplayBlocks`. _(R3.4)_
      _2026-12-10: Done. A heading that names the feature ("Requirements — Command palette") is kept._
- [x] T11 `StatusChipText` / `StatusChipKind`, plus `IsRevising`, `AskForChangesCommand` and
      `CancelReviseCommand` on `SpecPhaseViewModel`, with tests. _(R3.2, R3.6)_
      _2026-12-10: Done._
- [x] T12 `SpecStepView`: one picker-and-phase row, a card top row with the chip, Edit, Ask for
      changes and ⋯, the purpose sentence removed, and the inline revise box. _(R3.1–R3.3, R3.5–R3.7)_
      _2026-12-10: Done, with a render checkpoint for the revise box. Also: closed InfoBars are hidden
      (`Flow.axaml`), since each one added an empty Spacing slot, and a Markdown document's first
      block has no top margin._

## Phase D — Spec review quiz

- [ ] T13 `{{QuestionCount}}` in `ReviewQuestionsV1.txt`, `ReviewQuestionPrompt.Build(…, count)`,
      `ReviewQuestionCounts`, `QuizPlan`, with tests. _(R4.6, R4.7)_
- [ ] T14 `ReviewQuestionViewModel.AdvanceAsync`, with tests showing single-question behaviour is
      unchanged. _(R4.5)_
- [ ] T15 `ReviewQuizViewModel`, with tests (see design §5). _(R4.3–R4.8, R4.13)_
- [ ] T16 `SpecApprovalCheckViewModel` uses the quiz. `SpecApprovalChecks` asks for 6. Footer label.
      _(R4.2, R4.9)_
- [ ] T17 `ReviewQuizControl.axaml` with the shared option template, keyboard handling and live
      feedback. _(R4.3, R4.11, NFR-5)_
- [ ] T18 Spec step layout: the card beside the document at ≥ 1200 px, above it narrower.
      `MarkdownDocumentView.ScrollToLines` and the highlight. _(R4.5, R4.10)_
- [ ] T19 Code review page: spec-document items use the quiz. _(R4.12)_
- [ ] T20 Render checkpoints: quiz wide and narrow, a Code review spec item. Before/after
      screenshots for the PR. _(NFR-2, NFR-4)_

## Follow-up — WinUI (checked on Windows)

- [ ] W1 `ReviewQuizControl.xaml` and the Spec step placement, ported from T17 and T18.
- [ ] W2 Spec step declutter (T12) in `SpecStepView.xaml`. WinUI doesn't show phases yet, so this
      goes with porting Epic 36's phase UI.
