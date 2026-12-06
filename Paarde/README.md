# Paarde

**P**rompt **A**ssist **A**nd **R**eview **D**evelopment **E**nvironment

Paarde is a desktop app that sits between you and the [Claude Code CLI](https://github.com/anthropics/claude-code).
You describe a feature, fix, or new project in plain English; Claude Code does the work; Paarde turns
its response into a readable, step-by-step tutorial and lets you review, edit, and selectively apply
the proposed changes to your project before anything touches disk.

It's built for learning *with* an LLM, not just accepting its output blindly — every change comes
with an explanation, and nothing is written to your files until you choose to apply it.

## What it does

1. **Prompt** — point Paarde at a project folder, describe what you want, optionally attach context
   files, and send it to Claude Code.
2. **Tutorial** — Claude's response comes back as a plain-language explanation of what changed and
   why, broken down per file (and, where possible, per logical step within a file) rather than a
   wall of text.
3. **Diffs** — see exactly what changed, line by line, against what's currently on disk.
4. **Review and edit** — select or deselect individual files or hunks, edit the proposed code directly
   in-app before it's written, and apply only what you want.
5. **Apply, undo, revert** — apply the selected changes to disk, undo the last apply, or revert
   everything the current session has applied — all without leaving the app.
6. **Explore** — browse your whole project tree, gitignore-aware, with files touched by the current
   proposal marked; open any file, proposed or not, in a read-only preview. For C#/.NET projects, an
   optional background language server adds live diagnostics, go-to-definition, and find-references
   to that preview.
7. **History** — every run is saved. Browse past runs, re-run one as-is, or fork it (reload its
   prompt and working directory for editing) to continue down a different path.
8. **ToDo** — open any Markdown spec (a `specs/<feature>/tasks.md`, `ROADMAP.md`, …) as a
   hierarchical checklist. Check items off, add, edit, delete, move and indent them, filter and
   search, and Paarde writes the changes back into the Markdown with minimal, lossless edits. Edits
   made elsewhere (Explorer, another editor, Claude) are picked up live.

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
| UI styling/controls | [FluentAvaloniaUI](https://github.com/amwx/FluentAvalonia) (NavigationView shell, Fluent controls) |
| Code editor | [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) + [AvaloniaEdit.TextMate](https://github.com/AvaloniaUI/AvaloniaEdit) + [TextMateSharp.Grammars](https://github.com/danipen/TextMateSharp) for syntax-highlighted, editable code boxes |
| MVVM | [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`) |
| DI / hosting | `Microsoft.Extensions.Hosting` generic host, wired up in `Paarde.Avalonia/App.axaml.cs` |
| Domain/shared logic | `Paarde.Core` — parsing, diffing, apply orchestration, session persistence; UI-framework-agnostic so it's unit-testable without Avalonia |
| LLM integration | Shells out to the `claude` CLI (`Paarde.Core/Services/ClaudeCliRunner.cs`), streaming NDJSON (`stream-json`) for live progress |
| Code intelligence | Shells out to a Language Server Protocol server over stdio (`Paarde.Core/Services/StdioLanguageServerClient.cs`, `csharp-ls` by default) for Explorer's diagnostics/go-to-definition/find-references |
| Presentation logic | `Paarde.Presentation` — view models, settings/navigation contracts and non-UI app services; references no UI framework, so any front end (Avalonia today, WinUI 3 planned) can host it |
| Tests | xUnit (`Paarde.Core.Tests`, `Paarde.Presentation.Tests`, `Paarde.Avalonia.Tests`) |

### Project layout

```
Paarde.slnx
├─ Paarde.Core/                Domain models, services, shared diff/apply view models (no UI dependency)
├─ Paarde.Core.Tests/          Unit tests for Paarde.Core
├─ Paarde.Presentation/        View models, contracts, settings/app services (no UI dependency)
├─ Paarde.Presentation.Tests/  Unit tests for Paarde.Presentation, plus shared test fakes
├─ Paarde.Avalonia/            The Avalonia desktop app: views, controls, converters, Avalonia-backed
│                              service implementations, ShellViewModel, DI setup, Program.cs
└─ Paarde.Avalonia.Tests/      Unit tests for Avalonia controls/converters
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
```

Paarde runs the same way on Windows, Linux, and macOS — there's no platform-specific build step.

### Windows front end (WinUI 3)

`Paarde.WinUI` is a second, Windows-only front end over the same `Paarde.Presentation` view models,
with the same pages and features as the Avalonia app. Its code editor is
[Monaco](https://github.com/microsoft/monaco-editor) in WebView2. It lives in its own solution,
`Paarde.Windows.slnx`, which holds everything in `Paarde.slnx` plus the WinUI projects, so
`Paarde.slnx` still builds on Linux and macOS.

```bash
dotnet build Paarde.Windows.slnx

# Run the WinUI app
dotnet run --project Paarde.WinUI

# UI smoke tests (FlaUI): launch the built app, so they need an unlocked, interactive desktop
dotnet test Paarde.WinUI.UiTests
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

On the Explorer, Diffs, Tutorial, and History pages, drag the divider between a browse-list pane
(file tree, file list, or run list) and the pane next to it to resize it; dragging it all the way
to one side collapses that pane. Each page remembers its own pane widths between visits.

### 1. Main page

The landing page when Paarde opens: a quick "Getting started" walkthrough of the Prompt → Tutorial/
Diffs → Apply → Settings flow for first-time users, a **quick prompt** box that hands straight off
to the Prompt page, and - once you've run at least one prompt - **Recent runs** (reopen a past
run's prompt and working directory to edit before sending) and **Recent projects** (switch the
Prompt page's working directory to one you've used before) lists.

### 2. Prompt page

- **Project location** — click **Browse...** to choose the folder Claude Code should treat as its
  working directory. This is the folder it reads from and writes to. The **Recent...** dropdown
  next to it switches straight to a previously-used working directory without leaving this page.
- **Context files** — optionally attach specific files or a whole folder as extra context for the
  model, beyond what's in the working directory. You can also attach a file by typing `@` followed
  by part of its name directly in the prompt text box — a popup lists matching files (gitignore-aware)
  for you to pick from. **Suggest relevant files** ranks every file in the working directory against
  your prompt text (keyword matching, not a cloud embeddings call — no API key or extra setup needed)
  and lists candidates below; double-click one to attach it, or **Dismiss** to ignore the suggestions.
- **Prompt text** — describe what you want built, fixed, or changed, in plain English. A live
  estimated token count is shown above the box.
- **Preset** — a short instruction nudge appended ahead of your prompt: `General`, `Feature`,
  `Bugfix`, `Refactor`, or `Explain`.
- **Tutorial detail** — controls how deep the generated explanation goes: `Standard`, `Brief`, or
  `Detailed`.
- **Timeout** — how long to wait for the CLI before giving up.
- **Continue previous conversation** — resume the last run's Claude Code session instead of starting
  a new one, so a follow-up prompt has the prior turn's context.
- Click **Send to Claude Code** to run it. A progress ring, elapsed time, and a running character
  count show that a response is streaming in; once it completes you're told how many files are ready
  to review. **Cancel** stops an in-flight run.
- **Tool activity** — if **Enable read-only agent tools** is on (Settings page), a small collapsible
  list appears under the progress indicator as Claude reads, greps, or globs the project mid-run
  (e.g. "Reading `Foo.cs`"). Hidden when the setting is off or no tool has been used yet.

### 3. Explorer page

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

### 4. Diffs page

Pick a file from the list on the left to see a color-coded line-by-line diff against what's
currently on disk (or, for a brand-new file, the whole thing shown as additions). **Side-by-side**
toggles between that inline view and an old/new two-column layout. **Copy file contents** copies
the proposed content to your clipboard. If you arrived here by jumping from a tutorial step (see
below), a **Back to Tutorial** button returns you to that exact step.

### 5. Tutorial page

This is where you actually decide what to keep:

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

### 6. Terminal page

Run an arbitrary shell command against your project without leaving the app, in a real
PTY-backed terminal — the same terminal emulation (`Porta.Pty` + `XTerm.NET`) Epic 20's "Run"
toolbar uses, in its own independent slot.

- **What it is** — a full terminal emulator, not just an output pane. Your command runs through a
  real shell (`/bin/sh -c` on Linux/macOS, `cmd.exe /c` on Windows) inside a pseudo-terminal, in
  the working directory last picked on the Prompt page, so `&&`-chains, pipes, PATH resolution,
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

### 7. History page

Every run is persisted automatically. Select a past session from the list to see its files; use
**Fork** to reload that run's prompt and working directory onto the Prompt page for editing, or
**Re-run** to send it again immediately.

### 8. Settings page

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
of what's implemented, what's partial, and what's planned next.

## License

Licensed under the [Apache License, Version 2.0](LICENSE).

Nav icons use a subset of Google's [Material Symbols](https://github.com/google/material-design-icons)
font, also Apache-2.0 (`Paarde.Presentation/Assets/Fonts/MaterialSymbols-LICENSE.txt`;
regenerate with `tools/icons/subset-material-symbols.sh`).
