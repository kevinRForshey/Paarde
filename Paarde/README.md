# Paarde

**P**rompt **A**ssist **A**nd **R**eview **D**evelopment **E**nvironment

Paarde is a desktop app for **spec-driven development** with the
[Claude Code CLI](https://github.com/anthropics/claude-code). You write down what you want and how
it should work, approve it, and only then let the agent build it, one checked step at a time.
Every change the agent proposes comes back as a readable, step-by-step tutorial you review, edit
and selectively apply before anything touches disk.

It's built for learning *with* an LLM, not just accepting its output blindly. Specs are plain
Markdown in your repository, so they outlive the chat and get committed with the code.

![The five-step flow: an approved spec, its tasks, Build, Test and Save](docs/images/flow.gif)

## How it works

Paarde opens on a guided flow. The stepper in the toolbar shows the five steps, and each page has one
main button for what to do next.

```
 ① Project ──▶ ② Spec ─────────────────────────────▶ ③ Build ──▶ ④ Test ──▶ ⑤ Save
                 │                                      ▲           │
                 ├ a Requirements  (what & why)          └─ fix ─────┤
                 ├ b Design        (how)                             │
                 └ c Tasks         (steps, each → requirements)  ◀───┘ rework
                 each phase: draft → review/edit → Approve
```

1. **Project** — open a folder with code in it, or start a new one (optionally with git and a
   `specs/` folder).
2. **Spec** — describe the feature in a few sentences. The spec is written in three phases:
   **Requirements** (what and why), **Design** (how) and **Tasks** (the steps, each naming the
   requirements it serves). The agent drafts each phase from the ones already approved, or you
   write it yourself from template headings. You review it, edit it or ask the agent to revise
   it, then **Approve** it, which unlocks the next phase. For small changes, **Quick spec** is
   just a task list.
3. **Build** — only approved tasks can be built. Paarde sends the open tasks, with the
   requirements and design as context, to Claude Code, and shows the result as a tutorial to
   review and apply (see [Reviewing changes](#reviewing-changes)). The agent also reports which
   tasks it finished.
4. **Test** — runs your build and test commands, offers the agent's finished tasks for you to
   tick off, and recommends what's next: fix and build again, rework the spec, or continue.
5. **Save** — commit the work on a branch (with a drafted commit message) and optionally push.
   Nothing destructive, and nothing is committed until you say so.

| Spec: approved requirements | Spec: tasks traced to requirements |
|---|---|
| ![Spec step, Requirements phase](docs/images/spec-requirements.png) | ![Spec step, Tasks phase](docs/images/spec-tasks.png) |
| **Build: what the agent will do** | **Test: checks, then the tasks the agent says it finished** |
| ![Build step](docs/images/build.png) | ![Test step](docs/images/test.png) |

The **How Paarde works** card on the Project step explains this in one screen, and each step has a
**Why this step?** note. The step you're on is always the first tab in the centre, and the toolbar's
stepper and the **Flow** tool window (spec, phases and tasks as a tree) show where you are. Project
files, spec files, changes, the agent and History open from the icon strips down each side;
Terminal, Build, Run and Problems share the bottom panel; Settings and the full task editor open as
tabs beside the step. Click the step tab to carry on where you left off.

### Specs on disk

A spec is a folder, `specs/<name>/` (or `.kiro/specs/<name>/`), holding up to three Markdown
files and one small status file:

| File | Holds |
|---|---|
| `requirements.md` | Numbered requirements (`R1`, `R1.1`, `NFR-1`, `AC-1`, …) |
| `design.md` | How it will be built |
| `tasks.md` | A checklist; each task ends with the requirements it covers, e.g. `_(R1.2, R3)_` |
| `spec.json` | Which phases are approved, with a content hash of each approved file |

Any Markdown is accepted, and you can edit the files outside Paarde. If an approved file changes
after approval, its hash no longer matches and Paarde shows the phase as **Changed** so you can
review and approve it again. Before you approve tasks, Paarde lists requirements no task covers
and references to requirements that don't exist. Commit `spec.json` with the rest of the spec.

Paarde's own features are specified this way; see [`specs/`](specs/) (for example
[`specs/sdd-workflow/`](specs/sdd-workflow/)).

## Why Avalonia (cross-platform by design)

Paarde is built on [Avalonia UI](https://avaloniaui.net/) rather than a Windows-only framework like
WinUI/WPF. Avalonia renders its own UI instead of wrapping each OS's native widget set, so the same
XAML views and C# view models run unmodified on **Windows, Linux, and macOS** — there's one codebase,
not a native app per platform. [FluentAvaloniaUI](https://github.com/amwx/FluentAvalonia) layers a
Fluent/WinUI-style look (navigation shell, icons, dialogs) on top of that, so it looks and feels like
a modern desktop app on any of the three.

## Technology stack

| Layer | Technology |
|---|---|
| Runtime | .NET 10 |
| UI framework | [Avalonia](https://avaloniaui.net/) 11.3.x (`Paarde.Avalonia`) |
| UI styling/controls | [FluentAvaloniaUI](https://github.com/amwx/FluentAvalonia) (Fluent controls) |
| Code editor | [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) + [AvaloniaEdit.TextMate](https://github.com/AvaloniaUI/AvaloniaEdit) + [TextMateSharp.Grammars](https://github.com/danipen/TextMateSharp) for syntax-highlighted, editable code boxes |
| MVVM | [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`) |
| DI / hosting | `Microsoft.Extensions.Hosting` generic host, wired up in `Paarde.Avalonia/App.axaml.cs` |
| Domain/shared logic | `Paarde.Core` — parsing, diffing, apply orchestration, session persistence; UI-framework-agnostic so it's unit-testable without Avalonia |
| LLM integration | Shells out to the `claude` CLI (`Paarde.Core/Services/ClaudeCliRunner.cs`), streaming NDJSON (`stream-json`) for live progress |
| Code intelligence | Shells out to a Language Server Protocol server over stdio (`Paarde.Core/Services/StdioLanguageServerClient.cs`, `csharp-ls` by default) for Explorer's diagnostics/go-to-definition/find-references |
| Presentation logic | `Paarde.Presentation` — view models, settings/navigation contracts and non-UI app services; references no UI framework, so any front end (Avalonia, plus WinUI 3 as a preview) can host it |
| Tests | xUnit (`Paarde.Core.Tests`, `Paarde.Presentation.Tests`, `Paarde.Avalonia.Tests`), plus a headless render test of every flow page (`Paarde.Avalonia.RenderTests`, `Avalonia.Headless` + Skia) |

### Project layout

```
Paarde.slnx
├─ Paarde.Core/                Domain models, services, shared diff/apply view models (no UI dependency)
├─ Paarde.Core.Tests/          Unit tests for Paarde.Core
├─ Paarde.Presentation/        View models, contracts, settings/app services (no UI dependency)
├─ Paarde.Presentation.Tests/  Unit tests for Paarde.Presentation, plus shared test fakes
├─ Paarde.Avalonia/            The Avalonia desktop app: views, controls, converters, Avalonia-backed
│                              service implementations, ShellViewModel, DI setup, Program.cs
├─ Paarde.Avalonia.Tests/      Unit tests for Avalonia controls/converters
└─ Paarde.Avalonia.RenderTests/ Starts the real app headless and walks every flow page, failing on
                               any binding error (its own project: one Avalonia UI thread per process)
```

Dependencies run one way: `Paarde.Avalonia → Paarde.Presentation → Paarde.Core`. A front end
supplies views plus implementations of the UI-bound contracts in
`Paarde.Presentation/Contracts/Services` (`IUiDispatcher`, `INavigationService`,
`IThemeSelectorService`, `IWindowAppearanceService`, `IDialogService`, the file/folder pickers).

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- The [Claude Code CLI](https://github.com/anthropics/claude-code) installed and authenticated:
  ```
  npm install -g @anthropic-ai/claude-code
  claude login
  ```
  Paarde shells out to this CLI; it needs to be on your `PATH` (or pointed to explicitly — see
  Settings below) and already logged in.
- *(Optional)* [`csharp-ls`](https://github.com/razzmatazz/csharp-language-server) for Explorer's
  diagnostics/go-to-definition/find-references on C#/.NET projects:
  ```
  dotnet tool install --global csharp-ls
  ```
  Not required to run Paarde — if it's missing, those three features are simply inactive and
  everything else works as normal.
- *(Optional)* [Headroom](https://github.com/chopratejas/headroom) and [`uv`](https://github.com/astral-sh/uv)
  for the Headroom integration (Settings page). Not required to run Paarde — the integration is off
  by default, and if `headroom` is missing, the Headroom setup panel in Settings can install it via `uv`
  rather than requiring it up front.

## Building and running

```bash
# From the repository root
dotnet build Paarde.slnx

# Run the desktop app
dotnet run --project Paarde.Avalonia

# Run the test suites
dotnet test Paarde.Core.Tests
dotnet test Paarde.Presentation.Tests
dotnet test Paarde.Avalonia.Tests
dotnet test Paarde.Avalonia.RenderTests   # headless; no display needed
```

Paarde runs the same way on Windows, Linux, and macOS — there's no platform-specific build step.

### Windows front end (WinUI 3) — preview

`Paarde.WinUI` is a second, Windows-only front end over the same `Paarde.Presentation` view models.
**It's a preview:** the Epic 36 spec-driven flow (phase tabs, the Tools menu, agent-finished
tasks on Test) is built and tested in the Avalonia app first, and the WinUI pages still need
that pass (tasks W1–W4 in [`specs/sdd-workflow/tasks.md`](specs/sdd-workflow/tasks.md)). Use the
Avalonia app on Windows for the full workflow. Its code editor is
[Monaco](https://github.com/microsoft/monaco-editor) in WebView2. It lives in its own solution,
`Paarde.Windows.slnx`, which holds everything in `Paarde.slnx` plus the WinUI projects, so
`Paarde.slnx` still builds on Linux and macOS.

```bash
dotnet build Paarde.Windows.slnx

# Run the WinUI app
dotnet run --project Paarde.WinUI

# UI tests (FlaUI, also run by CI): launch the built app, so they need an unlocked, interactive desktop
dotnet test Paarde.WinUI.UiTests

# Page smoke run (CI does this on every push): opens every page, exits 1 on any logged error
Paarde.WinUI/bin/x64/Debug/net10.0-windows10.0.26100.0/win-x64/Paarde.WinUI.exe --smoke
```

- Needs Windows 10 version 2004 (build 19041) or later, x64 or ARM64, and the WebView2 runtime
  (part of Windows 11).
- Unpackaged and self-contained: no MSIX and no separate Windows App SDK runtime install.
- The first build downloads `monaco-editor` 0.57.0 from the npm registry and checks its SHA-512.
  Later builds use the copy in `obj/`.
- Both apps share one settings folder, `%AppData%/Paarde/ApplicationData`. Settings in the old
  `%AppData%/Paarde.Avalonia/ApplicationData` folder are moved there on first start.
- Leave the desktop alone while the UI smoke tests run. They won't send keys unless Paarde is the
  foreground window, so a test fails rather than typing somewhere else.

## Usage

On the Explorer, Diffs and History pages and in the review panel, drag the divider between a
browse-list pane (file tree, file list, or run list) and the pane next to it to resize it; dragging it all the way
to one side collapses that pane. Each page remembers its own pane widths between visits.

### The flow

See [How it works](#how-it-works) for the five steps. A few details:

- **Startup** — Paarde reopens your last project on the Spec step. With no project, it opens on
  the Project step.
- **Build** — the prompt is prefilled from the spec's open tasks; **Edit request** lets you change
  it before sending. While the agent works, **What the agent is doing** lists what it's reading
  and searching; **Stop** cancels the run. Build and Run are on the toolbar on every step, with
  their output in the bottom panel.
- **Agent panel** — the **Agent** tool window on the right strip, it lets you send a one-off prompt to Claude
  Code outside the flow. Its **Prompt** tab has the older options: context files (attach files, or type
  `@` and part of a name), **Suggest relevant files**, preset, tutorial detail, timeout and
  **Continue previous conversation**.

### Reviewing changes

The Build step shows the agent's response as a tutorial. This is where you decide what to keep:

- An **Overview** section at the top shows Claude's plain-language summary of the whole response,
  when one was given.
- Explanations and overview text render basic Markdown — bold/italic emphasis, `code` spans, and
  bullet/numbered lists — instead of flat text.
- Pick a file from the list to open it as a **tab** with its explanation and an **editable** code
  box — you can tweak Claude's proposed content before anything is applied. Picking more files
  opens more tabs, so you can switch between several without losing your place; a `*` on a tab
  marks unsaved edits, and **Close Tab** closes the active one.
- Where the response breaks a file's change into discrete steps, each shows its own numbered title
  ("Step N:"), explanation, a checkbox to include/exclude it, and **Apply this change** / **Explain
  further** / **View in Diff** buttons. A progress bar plus Previous/Next buttons above the steps
  list let you step through them in order; **View in Diff** jumps straight to that step's hunk on
  the Diffs page.
- Use **Select all / Select none / Invert selection** per file, or check/uncheck a file in the list
  to include or exclude it entirely.
- **Undo** / **Redo** revert your in-editor edits; **Revert to proposed** discards your edits back to
  Claude's output; **Revert to original** discards both, back to what's on disk right now.
- **Apply Selected** writes every selected change, across every selected file, to disk (with a
  confirmation prompt, and a warning if it would touch files with uncommitted git changes).
- **Undo Last Apply** restores files to their content from right before the most recent apply.
- **Revert All Applied** restores every file this session has touched back to its content from
  before the session started.
- **Refine selected file** sends a scoped follow-up instruction that only asks Claude to change the
  currently selected file, continuing the same conversation.
- **Export as Markdown** / **Export as HTML** save the overview and every file's steps as a
  self-contained document you can share or archive outside the app.

#### Enforced code review

**Settings ▸ Code review** can require that you read the agent's changes before applying them:

- **Off** (the default): the Build step works as described above.
- **Required**: a **Code review** list sits beside the changes. Select each file, read it, and
  tick **I've reviewed this file**; Apply stays disabled until every file is ticked. Editing a
  file, or changing which of its hunks are selected, clears its tick.
- **Super strict**: each file also needs a correct answer to a multiple-choice question before
  it can be ticked. A wrong answer draws a different question, and **Show lines** jumps to the
  part of the file the question is about.

On a large change (by default 20 files or 1000 changed lines; both are set in Settings), the
questions are asked about the spec's documents instead of every file. Required still needs a
tick on each file. While review is enforced, approving a Requirements, Design or Tasks phase
always needs a correct answer about that document.

The agent writes the questions. If it can't, Paarde makes simpler ones from the diff and says so.
If neither works, the step stays blocked until **Try again** succeeds. Answers are graded
locally ([ADR 7](docs/adr/0007-review-questions-multiple-choice.md)). History shows how each
applied run was reviewed. With **Add a Paarde-Review line to commit messages** on, the Save step's commit
message ends with a `Paarde-Review:` line.

A project can set a minimum for everyone who opens it by committing `.paarde/review-policy.json`
(**Create project policy from my settings** writes one):

```json
{
  "version": 1,
  "minimumMode": "required",
  "largeFileThreshold": 20,
  "largeLineThreshold": 1000,
  "commitTrailer": true
}
```

The policy can only make review stricter: `minimumMode` is `off`, `required` or `superStrict`,
and the settings it locks show why. If the file can't be read or has an unknown mode, Paarde
enforces Required until it's fixed and says why on the Spec and Build steps.

#### Diffs

**View in Diff** on a tutorial step opens the Diffs page. Pick a file from the list on the left to see a color-coded line-by-line diff against what's
currently on disk (or, for a brand-new file, the whole thing shown as additions). **Side-by-side**
toggles between that inline view and an old/new two-column layout. **Copy file contents** copies
the proposed content to your clipboard. If you arrived here by jumping from a tutorial step (see
above), a **Back to Tutorial** button returns you to that exact step.

### Tool windows and pages

These open from the icon strips, the toolbar, or **Search** (the command palette, Ctrl+Shift+P).
**Help: How Paarde works** in the palette shows the explainer card again.

#### Explorer

Browse the full file tree of your current working directory — not just the files touched by a
proposal. The tree is gitignore-aware (it matches your project's root `.gitignore` the same way
apply-time safety checks do) and always excludes `.git`. Files touched by the current proposal are
marked with a small accent dot next to their name. Select any file, proposed or not, to see its
content in a read-only, syntax-highlighted preview on the right.

If `csharp-ls` is installed (see Prerequisites), the preview also gets live code intelligence for
C#/.NET projects:

- **Diagnostics** — compiler errors and warnings are underlined as you browse; hover one to see the
  message.
- **Go to Definition** — press **F12** with the caret on a symbol to jump to where it's defined,
  even in another file.
- **Find References** — press **Shift+F12** to list every place the symbol under the caret is used,
  in a small popup; click one to jump there.

#### Terminal

Run an arbitrary shell command against your project without leaving the app, in a real
PTY-backed terminal — the same terminal emulation (`Porta.Pty` + `XTerm.NET`) Epic 20's "Run"
toolbar uses, in its own independent slot.

- **What it is** — a full terminal emulator, not just an output pane. Your command runs through a
  real shell (`/bin/sh -c` on Linux/macOS, `cmd.exe /c` on Windows) inside a pseudo-terminal, in
  the open project's folder, so `&&`-chains, pipes, PATH resolution,
  interactive prompts, and ANSI/color output all work the way they would in an actual terminal
  window.
- **How to use it** — type a command (e.g. `dotnet test`, `git log`, `vim`, `npm init`) and click
  **Run**. Output renders live as real VT100/ANSI terminal output (color, progress bars, cursor
  movement all render correctly), and you can click into the output pane and type to send
  keyboard input straight to the running process — so interactive programs (pagers, editors,
  password prompts, REPLs) work normally. **Cancel** stops the in-flight process. **Clear** wipes
  the screen without affecting anything running.
- **Independent from Run** — Terminal has its own PTY process, separate from the Run toolbar's, so
  running a command here doesn't stop or interfere with whatever Run has going, and vice versa.
- **Limits** — each **Run** starts a brand-new PTY process, so a `cd` or an exported environment
  variable from one command is gone by the next; there's no persistent shell session carried
  across runs the way a long-lived terminal window has.

#### History

Every run is persisted automatically. Select a past session from the list to see its files; use
**Fork** to reload that run's prompt and working directory into the Agent panel for editing, or
**Re-run** to send it again immediately.

#### Settings

- **Theme** — Light, Dark, or Default (follow the OS).
- **Claude Code CLI** — override the executable path and arguments if `claude` isn't on your `PATH`
  or you need custom flags.
- **Enable read-only agent tools** — lets Claude read files, search (grep), and list files (glob) in
  your project itself while it's generating a response, instead of only seeing whatever context you
  attached or Paarde inlined. It still can't write files or run commands — those stay off. Off by
  default, since this changes what the model can *do* mid-run, not just how it's invoked; check this
  box on the Settings page to turn it on. It applies to whichever LLM runner (Claude Code CLI or
  Anthropic API) is currently selected above it. Using it with the Claude Code CLI runner requires a
  CLI build that supports `--allowedTools`/`--permission-mode` — run `claude --version`, and if
  turning this on causes an error, upgrade with `npm install -g @anthropic-ai/claude-code`.
- **Prompt template** — view or override the instruction preamble sent ahead of every prompt;
  **Reset to default** restores the built-in template.
- **Code intelligence** — override the language server's executable path and arguments if
  `csharp-ls` isn't on your `PATH`, or swap in a different LSP-speaking server entirely.
- **Headroom integration** — optional integration with [Headroom](https://github.com/chopratejas/headroom),
  a token-savings proxy for Claude. **Check Headroom status now** opens an inline setup panel that
  walks through each step and offers the action for whatever's missing: [`uv`](https://github.com/astral-sh/uv)
  (needed to install Headroom), the `headroom` CLI (**Install with uv** runs
  `uv tool install "headroom-ai[all]"`), the local proxy on `127.0.0.1:8787` (**Start proxy**), and
  wiring the current project (**Wire project** runs `headroom init claude`).
  - **Route all prompts through Headroom** (off by default) sends every prompt, from either runner,
    through the local proxy. If the proxy isn't running, Paarde starts `headroom proxy` and waits for
    it. If it still can't be reached, the prompt fails with an error instead of quietly going
    straight to Anthropic. A proxy Paarde starts keeps running after Paarde exits.
  - **Automatically check Headroom on startup** (off by default) runs the older prompt-based check
    at launch. Declining one of its prompts snoozes that prompt for 24 hours.

## Project status

Paarde is under active development. See [ROADMAP.md](ROADMAP.md) for a detailed, honest breakdown
of what's implemented, what's partial, and what's planned next. [ARCHITECTURE.md](ARCHITECTURE.md)
explains how the code is layered, [docs/adr/](docs/adr/) records the decisions behind it, and
[CONTRIBUTING.md](CONTRIBUTING.md) covers commits and tests.

## License

Licensed under the [Apache License, Version 2.0](LICENSE).

Nav icons use a subset of Google's [Material Symbols](https://github.com/google/material-design-icons)
font, also Apache-2.0 (`Paarde.Presentation/Assets/Fonts/MaterialSymbols-LICENSE.txt`;
regenerate with `tools/icons/subset-material-symbols.sh`).
