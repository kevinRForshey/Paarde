# Design — Clean flow UI and spec review quizzes

Implements `requirements.md`. Logic goes in `Paarde.Core` / `Paarde.Presentation`. The Avalonia
views bind to it. WinUI gets the quiz card as follow-up task W1.

## 1. Visual foundation (R1) — built

| Change | Where |
|---|---|
| `ContentControlThemeFontFamily` set with `OnPlatform`: Segoe UI Variable Text / Segoe UI on Windows, `fonts:Inter#Inter` elsewhere. `Program` already calls `WithInterFont()`. | `Paarde.Avalonia/App.axaml` |
| Fluent v1 keys replaced: `SystemControlForegroundBaseLowBrush` → `DividerStrokeColorDefaultBrush`, `SystemControlBackgroundChromeMediumLowBrush` → `CardBackgroundFillColorDefaultBrush`, `SystemControlForegroundBaseMediumBrush` → `CardStrokeColorDefaultBrush` (cards) / `SurfaceStrokeColorFlyoutBrush` (popup chrome). | `ShellView`, `PromptView`, `ComposePanelControl`, `SettingsView`, `App.axaml` |
| `ThemeResourceTests`: scans `Paarde.Avalonia/**/*.axaml` for `{DynamicResource X}`, skips keys defined by an `x:Key` in the views, and calls `Application.TryFindResource(X, theme)` for Light and Dark. Checked that it fails on the old keys. | `Paarde.Avalonia.RenderTests/Flow/` |
| `FlowRenderSession.SaveScreenshot(name)`, called after each checkpoint when `PAARDE_RENDER_SHOTS` is set. | same |

Code surfaces already set `Cascadia Mono,Consolas,monospace` explicitly (`CodeEditor`,
`TerminalControl`, `MarkdownDocumentView`, diffs, command boxes), so only UI text changes.

## 2. Flow chrome (R2)

- **Shared styles** go in a new `Paarde.Avalonia/Styles/Flow.axaml`, included from `App.axaml`:
  `Border.card` (the name the pages already used; card background and stroke, radius 8, padding 20), `StackPanel.flow-page`
  (margin 24,16, spacing 16, max width 860, centred), `TextBlock.muted`, and the rail, header and
  footer classes moved out of `ShellView.axaml`. Spacing values live there as resources
  (`FlowPageMargin`, `FlowCardPadding`, `FlowCardSpacing`, `FlowInnerSpacing`).
- **Header column (R2.2):** the header's inner `StackPanel` gets `MaxWidth=860`,
  `HorizontalAlignment=Center`, inside a full-width band, matching `flow-page`.
- **Why this step (R2.3):** the Expander is replaced by a `HyperlinkButton`-styled `Button`
  (`Name="WhyThisStepButton"`) at the end of the help line, with a `Flyout` holding `WhyText`
  (max width 420). The render test's "why this step" checkpoint opens the flyout instead of
  expanding.
- **Run strip (R2.4):** `ShellView` row 0 (the Build/Run strip) and row 2 (the Output dock) move
  into the flow `DockPanel`, between the header and the frame, and under the footer for the dock.
  The binding is still `FlowGuide.ShowRunTools`, so no view-model change.

## 3. Spec step (R3)

`SpecStepView.axaml` is restructured. Only small view-model additions:

- `SpecPhaseViewModel.StatusChipText` ("Draft", "Approved 10 Dec", "Changed since approval") and
  `StatusChipKind` (for colour). These come from the existing status logic.
- `SpecPhaseViewModel.DisplayBlocks`: `DocumentBlocks` without a leading H1 that matches
  `SpecPhaseHeading.IsRedundant(phase, specName, text)` (R3.4). The rule is a new pure function in
  `Paarde.Core/Specs`, with tests: exact phase name, case, " — name" / " - name" / ": name"
  suffixes, and not-redundant cases ("Requirements for export v2 migration plan").
- `SpecPhaseViewModel.IsRevising` toggled by `AskForChangesCommand` / `CancelReviseCommand`
  (R3.6). `ReviseCommand` already exists.
- The phase card's top row: `[status chip] ……… [Edit] [Ask for changes] [⋯]`. `⋯` is a
  `MenuFlyout` with Unapprove / Use full spec / Edit tasks (shown when available).
- The picker row is a `Grid` (`Auto,Auto,*,Auto`): Spec label, ComboBox (min 240, max 360), the
  phase segmented control (three toggle-style buttons that keep today's `phase` classes and lock
  glyphs), then **+ New spec**.

## 4. Spec review quiz (R4)

### Core

- `ReviewQuestionPrompt.Build(..., int questionCount)`. `Prompts/ReviewQuestionsV1.txt` uses
  `{{QuestionCount}}` instead of the literal 3. Code files pass 3 and spec documents pass 6
  (`ReviewQuestionCounts.CodeFile`, `.SpecDocument`). Parser and validator are unchanged.
- `LocalQuestionGenerator.Generate(..., wholeDocument: true)` already returns up to 3 per kind.
  Spec documents have 2 kinds, so up to 6. No change, but it's covered by a test.
- `QuizPlan.Length(int distinctValidQuestions) => Math.Clamp(distinctValidQuestions, 0, 3)` (R4.7),
  with the target 3 as `QuizPlan.TargetLength`.

### Presentation

New `ReviewQuizViewModel` (in `ViewModels/Review/`). It wraps the existing draw and grade logic
rather than copying it:

```
ReviewQuizViewModel
  ctor(Func<bool, Task<QuestionPool>> loadPool, Random random)
  Question : ReviewQuestionViewModel     // the current question; reused for each draw
  Length, CorrectCount, CurrentNumber    // "Question 2 of 3"
  Dots : ObservableCollection<QuizDot>   // Done | Current | ToGo
  IsPassed, IsBlocked, IsShortDocumentNote
  QuestionsAnswered, WrongAnswers        // summed across the quiz (R4.13)
  NextCommand                            // after feedback; draws an unasked question
  ShowLinesCommand                       // forwards to Question.ShowLines
  event Passed
  LoadAsync(), ResetAsync()
```

To support this, `ReviewQuestionViewModel` gets one change: `AdvanceAsync()`, which draws the next
unasked question from the same pool (or refreshes the pool when it's used up), clears
`IsPassed` / feedback, and keeps `_asked`. The single-question uses (code files, Epic 37) don't call
it, so their behaviour is unchanged. A correct answer raises `Question.Passed`. The quiz counts it
and waits for **Next**. After `Length` correct answers it raises its own `Passed`.

`SpecApprovalCheckViewModel.Question` becomes `Quiz : ReviewQuizViewModel`. `Heading` changes to
"Quiz: <file name>". `SpecApprovalChecks.LoadPoolAsync` asks for 6 questions.
`CodeReviewViewModel` uses `ReviewQuizViewModel` for items of kind spec document (R4.12) and keeps
`ReviewQuestionViewModel` for code files.

`FlowFooter` primary label while a quiz is needed: "Answer {Length} questions to approve" (R4.9).
It replaces today's "Answer to approve" label in `SpecStepViewModel`'s footer logic, using
`Quiz.Length` once loaded and 3 before.

### Avalonia view

`Views/Review/ReviewQuizControl.axaml` is the review card: a header with the file name and "Question
n of m", the dots, the question text, four `RadioButton`s (keys 1–4), feedback text
(`AutomationProperties.LiveSetting="Polite"`), and the buttons **Check answer** / **Next question**
/ **Show in document** / **Ask the agent again** (fallback only). It reuses
`ReviewQuestionControl`'s option template, which moves to a shared `DataTemplate` resource.

`SpecStepView` places the card with a `Grid` whose columns switch at 1200 px (R4.10): a
`SizeChanged` handler in code-behind sets a `wide` class, and styles move the card between column 1
(width 360) and row 0. **Show in document** uses `MarkdownDocumentView.ScrollToLines(start, end)`
and a highlight adorner. That method is new, and maps source lines to blocks through the
`Line` / `EndLine` each `MarkdownBlock` already records.

## 5. Testing

- Core: `SpecPhaseHeading`, `QuizPlan`, the prompt's question count.
- Presentation: `ReviewQuizViewModel` with a seeded `Random` and stub pools. Covers 3 correct;
  wrong then correct (the count is kept and the replacement is unasked); pool exhaustion
  (refreshes once); short pools of 2, 1 and 0; reset on content change; counts summed; and the
  footer label.
- Render: flow walk checkpoints for the Spec step in wide and narrow layouts with a quiz open, and
  a Code review spec item with a quiz. No binding errors. R1.3 resource test.
