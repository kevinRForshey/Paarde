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

Paarde opens on a guided flow. The stepper in the toolbar shows the five steps, and each step has
one main button, bottom right, for what to do next.

```
 ① Project ──▶ ② Spec ─────────────────────────────▶ ③ Build ──▶ ④ Test ──▶ ⑤ Save
                 │                                      ▲  │ ▲       │
                 ├ a Requirements  (what & why)          │  └─┘ next  │
                 ├ b Design        (how)                 └── fix ─────┤
                 └ c Tasks         (steps, each → requirements)  ◀───┘ rework
                 each phase: draft → review/edit → Approve
```

1. **Project**: open a folder with code in it, or start a new one.
2. **Spec**: describe what you want, and choose how much planning it needs. A full spec is written
   in three phases, **Requirements**, **Design** and **Tasks**, and you approve each one. A
   **Check** panel points out problems before you approve, and the **Trace** tab shows which tasks,
   files and tests belong to each requirement.
3. **Build**: the agent builds the approved tasks one at a time. You review each change as a
   step-by-step tutorial before anything is written to disk.
4. **Test**: Paarde runs your build and test commands, and you tick off the tasks the agent says it
   finished. If a check fails, you go back to Build to fix it. When the work is finished,
   **Verify** shows the evidence for every requirement and closes the spec as **Done ✓**.
5. **Save**: commit the work with a message drafted from the spec, and optionally push.

| Spec: approved requirements | Spec: tasks traced to requirements |
|---|---|
| ![Spec step, Requirements phase](docs/images/spec-requirements.png) | ![Spec step, Tasks phase](docs/images/spec-tasks.png) |
| **Build: the agent's changes, as a tutorial** | **Test: checks, then the tasks the agent says it finished** |
| ![Build step reviewing changes](docs/images/build-review.png) | ![Test step](docs/images/test.png) |

[Using Paarde](#using-paarde) walks through each step in detail.

For a quick fix, a refactor by hand or a question about the open file, the **Spec | Code** switch
in the toolbar turns the same window into an editor with the agent beside it. There are no steps
in that mode, and the agent's changes are still reviewed before they're applied. See
[Code mode](#code-mode).

### Specs on disk

A spec is a folder, `specs/<name>/` (or `.kiro/specs/<name>/`), holding up to three Markdown
files and one small status file:

| File | Holds |
|---|---|
| `requirements.md` | Numbered requirements (`R1`, `R1.1`, `NFR-1`, `AC-1`, …) |
| `design.md` | How it will be built |
| `tasks.md` | A checklist; each task ends with the requirements it covers, e.g. `_(R1.2, R3)_` |
| `spec.json` | Which phases are approved, with a content hash of each approved file, and the verification state |
| `trace.json` | Written by Paarde: the files each task's applies changed |
| `verification.md` | Written when you close the spec: the evidence for each requirement |

Any Markdown is accepted, and you can edit the files outside Paarde. If an approved file changes
after approval, its hash no longer matches and Paarde shows the phase as **Changed** so you can
review and approve it again. Commit `spec.json`, `trace.json` and `verification.md` with the rest
of the spec.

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
| Presentation logic | `Paarde.Presentation` — view models, settings/navigation contracts and non-UI app services; references no UI framework, so it's tested without one |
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

Settings live in `%AppData%/Paarde/ApplicationData` (the platform's application-data folder on
Linux and macOS). Settings in the old `%AppData%/Paarde.Avalonia/ApplicationData` folder are moved
there on first start.

## Using Paarde

The screenshots below use a small demo project, `todo-cli`, with one spec, `csv-export`.

### 1. Open a project

The first time you start Paarde it opens on the **Project** step. The **Ready to go** card checks
that the Claude Code CLI is installed and logged in. If it can't find the CLI, the card offers
**Choose executable…** and **How to install**. The **How Paarde works** card explains the five
steps and lists the keyboard shortcuts. Dismiss it once you know them; **Help: How Paarde works**
in the command palette shows it again.

- **Open an existing project**: pick a folder that already has code in it, or choose one from
  **Recent projects**.
- **Start a new project**: give it a name and a parent folder. **Track changes with git** and
  **Add a specs folder** are both on by default.

After that, Paarde reopens your last project on the **Spec** step. To switch projects, use the
project name at the left of the toolbar.

### 2. Choose what to build

The Spec step lists the project's specs. Pick one from **Spec** to carry on with it, or click
**+ New spec**. Describe the feature in a few sentences, the way you'd explain it to a colleague,
then choose **How much planning?**:

![Describing a new spec and choosing how much planning it needs](docs/images/spec-describe.png)

| Option | What happens | Good for |
|---|---|---|
| **Full spec** | The agent drafts the requirements. You approve them, then the design, then the tasks. | New features |
| **Task list** | The agent drafts just the task list for you to approve. | Small, clear changes |
| **Just do it** | The agent plans, builds, tests and commits on its own, with no review step. | Tiny fixes |

Paarde marks one option **Suggested** based on your description. Click **or write the
requirements yourself** to start from a template with headings and hints instead of an agent
draft.

#### Writing and approving the phases

A full spec has three phases, shown as tabs above the document: **Requirements** (what and why),
**Design** (how) and **Tasks** (the steps). Each phase goes through the same loop:

1. **Draft**: the agent writes the phase from the ones already approved, or you click **Write it
   myself**.
2. **Review**: read the document. **Edit** changes the Markdown yourself. **Ask for changes**
   tells the agent what to change; it shows you its changes (lines marked `+` and `-`) and nothing
   is saved until you click **Accept the changes**.
3. **Approve**: the main button approves the phase and moves to the next one. The **⋯** menu has
   **Unapprove**, which puts the phase back to draft without changing the document.

Each task names the requirements it covers, shown as chips such as `R1.2`. **Open in task
editor** (in the **⋯** menu) opens a checklist editor for adding, reordering, indenting and ticking
off tasks.

#### Checking a phase

Each phase has a **Check** panel under the document. It checks again as you type, and a red chip
next to the phase's status counts the errors. It looks for:

- **Requirements:** IDs used twice, requirements with no text, vague words such as "fast",
  "easy" or "as needed", placeholders such as `TBD`, and a missing **Acceptance criteria** section.
- **Design:** placeholders.
- **Tasks:** requirements no task covers, references to requirements that don't exist, task IDs
  used twice, and tasks that name no requirement.

![The Check panel while editing requirements: an ID used twice and a vague word](docs/images/spec-check.png)

Click a finding to jump to its line. You can still approve a phase with errors, but Paarde asks
first. To keep a warning you've decided to live with, put `<!-- paarde-ignore: R1.3.3 -->` (the
rule's ID, shown in the finding's tooltip) on the same line or the line above. The panel shows how
many findings are ignored.

#### When requirements change

When you approve requirements again after changing them, Paarde compares them with the version you
approved last. If a changed or removed requirement is covered by tasks already ticked off, the
**Impact** dialog lists each change, old text → new, with those tasks. Tick the tasks to reopen and
click **Reopen N tasks and approve**: they're unticked in `tasks.md` with a dated note saying why,
so Build picks them up again. Added requirements show up too, with no tasks yet.

#### Tracing requirements to code

The **Trace** tab, next to the phase tabs, has one row per requirement, with:

- **Tasks:** how many of the tasks that cover it are done.
- **Files:** the files changed by those tasks' applies. Paarde records each apply in `trace.json`,
  and takes it out again if you undo it.
- **Tests:** lines in test projects that name the requirement, including test names
  (`R1_3_QuotesCommas` counts for R1.3).

![The Trace tab: R1.3 expanded to show its tasks, the files they changed and its tests](docs/images/spec-trace.png)

Expand a row to see the tasks, files and every line that mentions the requirement, and click one
to open it. The filters above the list find requirements with no tasks, with no tests, or changed
since they were last approved. **Rescan** looks through the project again.

When the tasks are approved, the main button reads **Build the next task →**.

#### Just do it

**Just do it** skips the review steps. You type what you want changed, and the agent plans a short
task list, builds each task, runs your build and test checks, and fixes failures up to three times.
Then it commits, and pushes if **Push when the checks pass** is ticked. If the checks still fail
after three fixes, nothing is committed. If the change turns out to be bigger, Paarde turns it into
a spec for you to review first.

### 3. Build

Build only runs tasks from an approved task list, one task at a time. The card shows the task, the
requirements it covers and how many tasks are left. **Edit request** lets you change what's sent to
the agent; it gets the task, with the requirements and design as context.

![Build step, ready to run the next task](docs/images/build.png)

Click **Run agent**. While the agent works, **What the agent is doing** says what it's reading and
editing, and **Stop** cancels the run. The status bar shows when Claude is thinking.

When the agent finishes, its changes come back as a tutorial for you to review. Nothing has been
written to disk yet.

#### Reviewing changes

![Reviewing the agent's changes on the Build step](docs/images/build-review.png)

- The **Overview** at the top is the agent's plain-language summary of the whole change.
- The file list shows every file the agent wants to change. Untick a file to leave it out. Pick a
  file to see its steps; it also opens as a tab with an **editable** code box, so you can change
  the agent's code before it's applied.
- Each step has a title, an explanation and a checkbox to include or exclude just that change.
  **Apply this change** applies only that step. **Explain further** asks the agent for more
  detail, and **Ask a question about this step…** asks anything else. **View in Diff** opens the
  file's diff at that step. **Previous** and **Next** move through the steps in order.
- **Select all**, **Select none** and **Invert selection** work on the selected file's steps.
- **Revert to proposed** drops your edits and goes back to the agent's code. **Revert to
  original** goes back to what's on disk now.
- **Refine selected file** sends a follow-up instruction about just that file, in the same
  conversation.
- **Export as Markdown** and **Export as HTML** save the overview and every step as a document you
  can share.
- **Stage applied files in git** (on by default) stages what you apply, ready for the Save step.

When you're happy, click **Apply N changes**. Paarde asks you to confirm, and warns you if a file
already has uncommitted changes in git. Afterwards, **Undo these changes** puts the files back as
they were and unticks the task. Then you choose whether to build the next task or test first.

**View in Diff** opens a colour-coded diff of the file against what's on disk now; a new file shows
as all additions. **Side-by-side** switches between the inline view and two columns, **Previous
change** and **Next change** jump between changes, and **Copy file contents** copies the proposed
file to the clipboard.

#### Enforced code review

**Settings ▸ Code review** can require you to read the agent's changes before you apply them:

- **Off** (the default): the Build step works as described above.
- **Required**: a **Code review** list sits beside the changes. Select each file, read it, and
  tick **I've reviewed this file**. **Apply** stays disabled until every file is ticked. Editing a
  file, or changing which of its steps are selected, clears its tick.
- **Super strict**: you also have to answer a multiple-choice question about each file before you
  can tick it. A wrong answer gets you a different question, and **Show lines** jumps to the part
  of the file the question is about.

![Code review required: one file reviewed, one to go](docs/images/code-review.png)

On a large change (by default 20 files or 1000 changed lines; you can change both in Settings),
the questions are about the spec's documents instead of every file. Required review still needs a
tick on each file. While review is enforced, approving a Requirements, Design or Tasks phase always
needs a correct answer about that document.

The agent writes the questions. If it can't, Paarde makes simpler ones from the diff and says so.
If neither works, the step stays blocked until **Try again** succeeds. Answers are checked locally
([ADR 7](docs/adr/0007-review-questions-multiple-choice.md)). History shows how each applied run
was reviewed. With **Add a Paarde-Review line to commit messages** on, the Save step's commit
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

The policy can only make review stricter: `minimumMode` is `off`, `required` or `superStrict`, and
the settings it locks say why. If the file can't be read or has an unknown mode, Paarde enforces
Required until it's fixed and says why on the Spec and Build steps.

### 4. Test

The first time, Test asks for your project's **Build** and **Test** commands (for example
`dotnet build` and `dotnet test`); you can change them later in Settings. Paarde runs them and
shows each check as passed or failed, with the full output a click away.

- **The agent says it finished** lists the tasks the agent claims it completed. Untick any that
  aren't really done, then click **Mark N tasks done** to tick them in `tasks.md`, or
  **Don't mark them**.
- If a check fails, **What went wrong** shows the errors, and the main button takes you back to
  Build with the failures in the request, for another round.
- **Other options ▾** has the less common choices, such as reworking the spec.

#### Verify and close the spec

The **Verify the spec** card, below the checks, lists every requirement and acceptance criterion
with the evidence that it's met:

| Chip | Means |
|---|---|
| **Tested** | A test names it, and the last check run passed |
| **Agent checked** | You clicked **Ask the agent to verify**, and the agent read the code and judged it met, with the lines it relied on |
| **Signed off** | You checked it yourself (**⋯** → write a note → **Sign off**) |
| **Not met** | The agent or you found it isn't done yet |
| **No evidence** | Nothing yet |

![The Verify card: requirements tested, checked by the agent, signed off and not yet met](docs/images/verify.png)

The agent only judges the items no test covers, and its run is kept apart from the Build
conversation. **⋯** on any row lets you sign it off, mark it not met, or clear your verdict.

**Close spec** is enabled once every item has evidence. It writes `verification.md` with the
evidence for each item and marks the spec **Done ✓** in the spec list. If some items can't be met
now, **Close with exceptions…** closes the spec anyway, with a note for each open item that goes in
the record. If you later change a closed spec's requirements, it shows as **Reopened** until you
verify and close it again.

### 5. Save

Save shows what changed and a commit message drafted from the spec. Edit the message if you like.

![Save step with a drafted commit message](docs/images/save.png)

- **Show details** lists the changed files. Tick the ones to commit, or use **Stage all** and
  **Unstage all**; **Save only the ticked files** commits just those.
- **New branch** and **Create & switch** move the work onto a branch first.
- **Push…** pushes the commit.
- **Next spec →** starts the next spec; **Finish this spec for now** stops here.

If the folder isn't a git repository yet, Save offers to initialize one. Nothing is committed until
you say so.

## Code mode

The flow is for building a feature. For everything else (a one-line fix, a refactor done by hand,
a question about the open file) switch to **Code mode** with the **Spec | Code** switch at the left
of the toolbar, **Ctrl+Shift+M**, or **Switch to Code mode** in the command palette. The switch is
instant. Open files, unsaved edits, the terminal, a running program and an agent run in progress
all carry over, and switching back puts the flow where you left it. Each project folder remembers
its mode, and a project opened for the first time starts in Spec mode.

![Code mode: Program.cs with the agent's proposed change, and the Agent panel's Review tab](docs/images/code-mode.png)

- **Layout**: the stepper gives way to the open file's breadcrumb, and the step tab and Flow tool
  window are hidden. The first time, Project opens on the left, Agent on the right and Terminal at
  the bottom. After that Code mode keeps its own layout, so your Spec-mode layout doesn't change.
- **Start page**: with no file open, the centre offers **Go to file** (Ctrl+P), **Ask the agent**,
  your recent files, and, with no project open, **Open folder** and your recent projects.
- **The agent**: type any request in the Agent panel. The open file and the selection are sent
  along as context chips, which you can remove, and `@` adds more files. The proposed changes show
  as a diff in the file's gutter and in the **Review** tab, where you untick, edit and **Apply**
  them as on the Build step, with backups and **Undo**. [Enforced code review](#enforced-code-review)
  applies here too.
- **Autocomplete**: typing `.` in the editor opens a list of members that can follow it, taken
  from the names that come after a `.` elsewhere in the open file. Keep typing to narrow the list.
  **Up** and **Down** move through it, **Enter** or **Tab** inserts the selected item, and
  **Escape** closes it without changing anything. With the mouse, click an item to select it and
  double-click to insert it; a click outside the list closes it.
- **Kept apart from your specs**: Code mode has its own agent session. Its runs never become the
  Build step's result, tick a task, or appear in the trace or Verify, and the Build step's review
  waits untouched in Spec mode. History marks Code-mode runs with a **Code** chip.
- **Alt+1 … Alt+5** and **Alt+0** switch back to Spec mode and then go to that step or the Flow
  window.

Two bridges move work between the modes:

- **Turn into a spec**, at the top of the Agent panel (or **Turn chat into a spec** in the
  palette), is for a chat that grew into a feature. It switches to Spec mode and opens **+ New
  spec** with the description filled in: what you asked, the files your applied changes touched,
  and a suggested name. Nothing is drafted until you start it, and the chat stays as it was.
- **Edit code by hand**, the pencil on an open task of an approved task list (on the Spec step,
  in the Flow window and on the Build step), is for a task that's quicker to write yourself. It
  switches to Code mode, opens the task's files, and shows a bar above the editor: *Working on T6:
  …*, with the number of files changed, **Mark done**, **Back to spec** and **Stop**. **Mark done**
  asks you to review the changed files when code review is on, ticks the task in `tasks.md`,
  records the files in `trace.json`, and takes you back to the Spec step. Edits made in the
  terminal or another editor count too. The task bar survives a restart, and **Stop** leaves the
  task open.

## Around the flow

The flow is the main way to work, but the window around it works like an IDE.

![The Project tool window beside the Spec step](docs/images/project-files.png)

- **Toolbar**: the project and branch on the left, then the **Spec | Code** switch and the step
  stepper (the file breadcrumb in Code mode), and on the right **Save tokens**, **Search**, **Settings**, and the Build, Run and Stop buttons with their
  run configuration.
- **Left strip, top**: **Flow** (the spec, its phases and tasks, and the five steps as a tree),
  **Project** (the file tree), **Spec files**, and **Changes** (git status).
- **Left strip, bottom**: **Terminal**, **Build**, **Run** and **Problems**, which share the
  bottom panel.
- **Right strip**: **Agent** and **History**.
- **Centre**: the step you're on is always the first tab. Files, History and Settings open as tabs
  beside it. Click the step tab to carry on where you left off. A tab can be pinned or split to the
  right.
- **Status bar**: where you are, the branch and its changes, the language server, and a spinner
  while Claude is thinking.

### Keyboard shortcuts

| Keys | Does |
|---|---|
| Ctrl+Enter | Runs the main button when it drafts, runs the agent, runs checks or moves on. Applying, approving and saving still need a click. |
| Alt+1 … Alt+5 | Go to Project, Spec, Build, Test or Save |
| Ctrl+Alt+← / → | Previous or next step |
| Ctrl+Shift+P | Command palette (also **Search** on the toolbar) |
| Ctrl+P | Open a file by name |
| Alt+0, Alt+6, Alt+7, Alt+8, Alt+9 | Flow, Project, Spec files, Changes, Problems |
| Alt+F12 | Terminal |
| Ctrl+Shift+M | Switch between Spec mode and [Code mode](#code-mode) |

![The command palette, filtered to "go to"](docs/images/command-palette.png)

### Project files and code intelligence

The **Project** tool window shows the whole project folder as a tree. It follows your
`.gitignore` and always hides `.git`. Files the agent proposes to change are marked with a dot.
Pick a file to open it as a tab, with syntax highlighting.

If `csharp-ls` is installed (see [Prerequisites](#prerequisites)), C# files also get:

- **Diagnostics**: compiler errors and warnings are underlined; hover one to see the message.
- **Go to Definition**: **F12** jumps to where the symbol under the caret is defined, even in
  another file.
- **Find References**: **Shift+F12** lists every place the symbol is used; click one to jump there.

### Agent

The **Agent** tool window sends a one-off prompt to Claude Code outside the flow. Its **Prompt**
tab has the extra options: context files (attach them, or type `@` and part of a name),
**Suggest relevant files**, preset, tutorial detail, timeout and **Continue previous
conversation**. The answer comes back as a tutorial to review, the same as on the Build step.

### Terminal, Build, Run and Problems

The bottom panel holds four tools:

- **Terminal** runs any command in the project folder in a real terminal, so colours, progress bars
  and interactive programs such as editors and password prompts work. Click into the output to type
  into the running program. **Cancel** stops it and **Clear** wipes the screen. Each **Run** starts
  a new shell, so a `cd` or an exported variable doesn't carry over to the next command. Terminal is
  separate from Run, so one never stops the other.
- **Build** and **Run** show the output of the toolbar's Build and Run buttons.
- **Problems** lists build errors and warnings.

### History

Every agent run is saved. **History** opens as a tab: pick a past run to see its files and how they
were reviewed. **Fork** loads that run's prompt into the Agent panel for editing, and **Re-run**
sends it again.

### Save tokens

The **Save tokens** checkbox on the toolbar cuts the tokens Claude uses. Its menu chooses which
optimizations to use:

- **Headroom**: routes prompts through a local [Headroom](https://github.com/chopratejas/headroom)
  proxy, installing it with [`uv`](https://github.com/astral-sh/uv) if needed.
- **RTK**: installs [RTK](https://github.com/rtk-ai/rtk) and sets it up for Claude Code, to shorten
  command output.
- **Skip build output**: stops Claude from reading folders such as `node_modules`, `bin`/`obj`,
  `.venv` and `__pycache__`, through the project's `.claude/settings.local.json`.

Unticking the box undoes only what Paarde set up.

### Settings

Settings opens as a tab. The common sections come first; the rest are under **Advanced**. Type in
**Search settings** to find one.

![Settings: theme, agent, build and test commands, code review](docs/images/settings.png)

- **Theme**: Light, Dark, or Default (follow the OS).
- **Agent**: use the **Claude Code CLI** (the default) or the **Anthropic API** directly. Set the
  CLI's path if `claude` isn't on your `PATH`.
  - **Enable read-only agent tools** lets the agent read, search and list files in your project
    while it works, instead of only seeing what Paarde sends it. It still can't write files or run
    commands. It's off by default. With the CLI it needs a version that supports
    `--allowedTools`; if turning it on causes an error, upgrade with
    `npm install -g @anthropic-ai/claude-code`.
- **Build & test**: the commands the Test step and the post-apply checks run.
- **Code review**: Off, Required or Super strict (see
  [Enforced code review](#enforced-code-review)), the large-change limits, and the commit-message
  line.
- **Advanced**:
  - **Arguments**: extra arguments for the CLI.
  - **Anthropic API**: the API key and model, for the direct API runner.
  - **Headroom**: **Check Headroom status now** opens a setup panel that installs `uv` and
    Headroom, starts the proxy on `127.0.0.1:8787`, and wires up the project. **Route all prompts
    through Headroom** sends every prompt through the proxy, starting it if needed; if it still
    can't be reached, the prompt fails rather than going straight to Anthropic. A proxy Paarde
    starts keeps running after Paarde exits.
  - **Code intelligence**: the language server's path and arguments, if `csharp-ls` isn't on your
    `PATH` or you want a different LSP server.
  - **Run configurations**: what the toolbar's Run button starts.
  - **Prompt template**: view or change the instructions sent ahead of every prompt; **Reset to
    default** restores them.
  - **Backdrop**: the window's background effect.

![Paarde in the dark theme](docs/images/dark.png)

### Retaking the screenshots

The images in `docs/images` come from a headless render test with a demo project:

```bash
PAARDE_README_SHOTS=<folder> dotnet test Paarde.Avalonia.RenderTests --filter "FullyQualifiedName~ReadmeScreenshots"
```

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
