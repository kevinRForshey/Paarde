# 7. Review questions are multiple choice and graded locally

**Status:** Accepted, 2026-12-09

## Context

Epic 37 (`specs/enforced-code-review/`) makes someone show they read a change before applying
it. Super strict mode asks a question about each file, and approving a spec phase always asks one
about the document. A free-text answer would need the agent to grade it. That costs another run
per answer, it's slow, the grade differs from run to run, and it fails when the agent is offline.
The other option, letting the person continue when no question can be made, would make
enforcement optional in practice.

## Decision

1. **Every question is multiple choice with four options and one correct answer.** Paarde grades
   the answer locally, with no agent call.
2. **The agent writes the questions** (`Prompts/ReviewQuestionsV1.txt`) in one run per batch,
   with no resumed session. Paarde checks each question (`ReviewQuestionValidator`) and drops any
   that fail, then shuffles the options.
3. **Paarde writes local questions from the diff when the agent can't** (`LocalQuestionGenerator`):
   for example, which of four lines the change adds, or which requirement a sentence comes from. The page
   says the question was generated locally and offers "Ask the agent again".
4. **There's no ungraded path.** If neither the agent nor the local generator can produce a
   question, the step stays blocked, with the reason and a Try again button. A wrong answer draws
   a different question.

## Consequences

- An answer is graded instantly and the same way every time, and grading works offline.
- Multiple choice tests recognition, not recall. That's enough to show someone read the change,
  but not that they understood it in depth.
- Local questions are shallower than the agent's, and the page says so when one is shown.
- Super strict mode can block work until the agent is reachable or the file has enough content for a
  local question. The project policy decides whether that's acceptable.
