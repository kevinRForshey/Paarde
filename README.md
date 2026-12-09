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

Two front ends share the same view models and services:

- **Paarde.Avalonia**: the full app, on Windows, Linux and macOS.
- **Paarde.WinUI** (preview): a native Windows (WinUI 3) app with a Monaco code editor. It
  doesn't have all of the spec-driven workflow yet, so use the Avalonia build for that.

## Quick start

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the Claude Code CLI, installed and
logged in. The code lives in the [`Paarde/`](Paarde) folder:

```bash
cd Paarde

# Any platform
dotnet build Paarde.slnx
dotnet run --project Paarde.Avalonia

# Windows only: the solution that also builds the WinUI app (preview)
dotnet build Paarde.Windows.slnx
dotnet run --project Paarde.WinUI
```

## More

- [`Paarde/README.md`](Paarde/README.md) — the full guide: prerequisites, building, testing, and
  how to use each page.
- [`Paarde/ARCHITECTURE.md`](Paarde/ARCHITECTURE.md) — how the code is layered, in one page, with
  the decisions behind it in [`Paarde/docs/adr/`](Paarde/docs/adr/).
- [`Paarde/ROADMAP.md`](Paarde/ROADMAP.md) — what's implemented, what's partial, and what's planned.
- [`Paarde/CONTRIBUTING.md`](Paarde/CONTRIBUTING.md) — commits, tests and the coverage floor.

## License

Licensed under the [Apache License, Version 2.0](LICENSE).
