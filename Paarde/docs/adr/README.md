# Architecture decision records

Short records of decisions that shape the code: the context, what was decided, and what it
costs. A superseded record stays, with a note pointing at its replacement. New records take the
next number and use the same headings.

| # | Decision | Status |
|---|---|---|
| [0001](0001-avalonia-primary-ui.md) | Avalonia is the primary UI framework | Accepted, 2026-10-01 |
| [0002](0002-ui-free-presentation.md) | View models live in a UI-free Presentation library | Accepted, 2026-11-09 |
| [0003](0003-two-front-ends-winui-preview.md) | Two front ends; WinUI 3 ships as a preview | Superseded by 0008 |
| [0004](0004-spec-json-content-hashes.md) | Phase approvals are content hashes in `spec.json` | Accepted, 2026-12-08 |
| [0005](0005-flow-is-the-only-shell.md) | The guided flow is the only shell; interface modes are removed | Accepted, 2026-12-08; amended by 0009 |
| [0006](0006-error-handling-policy.md) | Error handling: filtered catches, guarded `async void`, warnings as errors | Accepted, 2026-12-08 |
| [0007](0007-review-questions-multiple-choice.md) | Review questions are multiple choice and graded locally; local fallback, no ungraded path | Accepted, 2026-12-09 |
| [0008](0008-retire-winui-front-end.md) | The WinUI 3 front end is retired; Avalonia is the only front end | Accepted, 2026-12-17 |
| [0009](0009-two-work-modes.md) | One shell, two work modes: Spec and Code | Accepted, 2026-12-21 |
