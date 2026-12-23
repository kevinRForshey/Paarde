# Paarde
Pronounced like Party, but with a soft t like pardy.


**P**rompt **A**ssist **A**nd **R**eview **D**evelopment **E**nvironment

Paarde is a desktop app for **spec-driven development** with the
[Claude Code CLI](https://github.com/anthropics/claude-code). You write down what you want
(requirements), how it should work (design) and the steps (tasks), approve each one, and only then
let the agent build it. Every change the agent proposes comes back as a readable, step-by-step
tutorial you review, edit and selectively apply before anything touches disk.

![Spec, Build, Test and Save in Paarde](Paarde/docs/images/flow.gif)

It's built for learning *with* an LLM, not just accepting its output blindly. Specs are plain
Markdown in your repository, so they outlive the chat and get committed with the code.

Paarde is an [Avalonia](https://avaloniaui.net/) app that runs on Windows, Linux and macOS.

## Quick start

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the Claude Code CLI, installed and
logged in. The code lives in the [`Paarde/`](Paarde) folder:

```bash
cd Paarde

dotnet build Paarde.slnx
dotnet run --project Paarde.Avalonia
```

## Using Paarde

1. **Project**: open a folder with code in it, or start a new one. Paarde checks that Claude Code
   is installed and logged in.
2. **Spec**: click **+ New spec**, describe what you want, and choose how much planning it needs:
   a **Full spec** (requirements, design and tasks, each approved), just a **Task list**, or
   **Just do it** for tiny fixes the agent plans, builds, tests and commits on its own. A
   **Check** panel flags vague or missing requirements, and the **Trace** tab links each
   requirement to its tasks, changed files and tests.

   ![Describing a new spec](Paarde/docs/images/spec-describe.png)

3. **Build**: click **Run agent** to build the next task. The agent's changes come back as a
   step-by-step tutorial. Untick what you don't want, edit the code, ask questions about any step,
   then click **Apply**. Nothing is written to disk before that.

   ![Reviewing the agent's changes](Paarde/docs/images/build-review.png)

4. **Test**: Paarde runs your build and test commands, and you tick off the tasks the agent says it
   finished. A failing check sends you back to Build with the errors. **Verify** then shows the
   evidence for each requirement (a passing test, the agent's check, or your sign-off) and closes
   the spec as **Done ✓**.

   ![Verifying a spec](Paarde/docs/images/verify.png)
5. **Save**: commit with a message drafted from the spec, and push if you like.

**Code mode** is for work that doesn't need a spec: a quick fix, a refactor by hand, or a question
about the open file. Flip the **Spec | Code** switch in the toolbar (or press **Ctrl+Shift+M**) and
the same window becomes an editor with the agent beside it. There are no steps, and the agent's
changes are still shown as diffs to review before they're applied. A chat that grows into a feature
can be turned into a spec, and a spec task can be done by hand in Code mode and then ticked off.

![Code mode: a file with the agent's proposed change beside the Agent panel](Paarde/docs/images/code-mode.png)

**Ctrl+Enter** runs the main button, **Alt+1…5** jump to a step, and **Ctrl+Shift+P** opens the
command palette. Settings has light and dark themes, the build and test commands, and an optional
enforced code review. The [full guide](Paarde/README.md#using-paarde) covers every step in detail.

| Settings | Dark theme |
|---|---|
| ![Settings](Paarde/docs/images/settings.png) | ![Paarde in the dark theme](Paarde/docs/images/dark.png) |

## More

- [`Paarde/README.md`](Paarde/README.md) — the full guide: prerequisites, building, testing, and
  how to use each page.
- [`Paarde/ARCHITECTURE.md`](Paarde/ARCHITECTURE.md) — how the code is layered, in one page, with
  the decisions behind it in [`Paarde/docs/adr/`](Paarde/docs/adr/).
- [`Paarde/ROADMAP.md`](Paarde/ROADMAP.md) — what's implemented, what's partial, and what's planned.
- [`Paarde/CONTRIBUTING.md`](Paarde/CONTRIBUTING.md) — commits, tests and the coverage floor.

## License

Licensed under the [Apache License, Version 2.0](LICENSE).
